// Program: self-test checks for the pattern library, settings file migration and debug logging.
using System.Numerics;

internal static partial class Program
{
    /// <summary>Settings save leaves no temp file, device serials are scrubbed from logs, and a diagnostic with an unwritable path returns 1.</summary>
    private static void AppHardeningChecks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ovr-hardening-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "settings.json");
            var file = new SettingsFile(path);
            file.Save(new AppSettings { Mode = TeleportMode.Circle });
            file.Save(new AppSettings { Mode = TeleportMode.Flight });
            Check(file.Load().Mode == TeleportMode.Flight && !File.Exists(path + ".tmp") && !File.ReadAllBytes(path).AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }),
                "Saving settings twice leaves the latest file readable (no BOM) and no temp file");

            string scrubbed = LogExport.Scrub("tracker LHR-1A2B3C4D and lhr-0000ffff ok", "nobody", []);
            Check(!scrubbed.Contains("1A2B3C4D") && !scrubbed.Contains("0000ffff") && scrubbed.Contains("LHR-<serial>"), "Lighthouse serial numbers are removed from exported logs");

            // Fake headset, controller and tracker serials named in a "serial number '...'" line vanish everywhere in the export.
            const string fakeLog = "Found tracked device with serial number 'FAKEQ1234567_Controller_Left'\nUsing existing HMD oculus.FAKEQ1234567\n" +
                "/devices/vive_ultimate_tracker/FAKETR9876543 serial number 'NN-FAKETR9876543' base LHB-0A1B2C3D";
            string[] fakeSerials = LogExport.FindSerials(fakeLog);
            string serialScrubbed = LogExport.Scrub(fakeLog, "nobody", [], serials: fakeSerials);
            Check(!serialScrubbed.Contains("FAKEQ1234567") && !serialScrubbed.Contains("FAKETR9876543") && !serialScrubbed.Contains("0A1B2C3D") &&
                serialScrubbed.Contains("oculus.<serial>") && serialScrubbed.Contains("LHB-<serial>"),
                $"Quest and tracker serials from the SteamVR log are removed from every spelling in the export: {serialScrubbed}");

            int code = RunDiagnostic(Path.Combine(folder, "missing", "out.txt"), () => throw new InvalidOperationException("test"));
            Check(code == 1, "A diagnostic with an unwritable output path returns 1 instead of crashing");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>An unreadable settings.json is backed up, never replaced by defaults at start; small mistakes in the file are tolerated.</summary>
    private static void SettingsLoadFailureChecks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ovr-bad-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "settings.json");
            var file = new SettingsFile(path);
            void Write(string json) => File.WriteAllText(path, json);

            Write("{ \"Mode\": \"Circle\", \"Enabled\": false, // note\n  \"StartMinimized\": true, }");
            Check(file.Load() is { Mode: TeleportMode.Circle, Enabled: false, StartMinimized: true },
                "A settings file with a trailing comma or a comment still loads");
            Write("""{"Mode":"FlyingPig","Enabled":false}""");
            Check(file.Load() is { Mode: TeleportMode.Teleport, Enabled: false },
                "An unknown Mode name falls back to the default mode and keeps the other settings");
            Write("""{"Mode":99,"StartMinimized":true}""");
            Check(file.Load() is { Mode: TeleportMode.Teleport, StartMinimized: true }, "An unknown Mode number falls back to the default mode");
            file.Save(new AppSettings { Mode = TeleportMode.Flight });
            Check(File.ReadAllText(path).Contains("\"Mode\": \"Flight\"") && file.Load().Mode == TeleportMode.Flight, "Mode is still written as its name");

            string broken = "{ \"Mode\": \"Circle\", \"Circle\": ";
            Write(broken);
            bool threw = false;
            try { file.Load(); } catch (System.Text.Json.JsonException) { threw = true; }
            Check(threw, "A truncated settings file fails to load (so the app can back it up)");

            string? first = file.BackUpBadFile(new DateTime(2026, 1, 2, 3, 4, 5));
            string? second = file.BackUpBadFile(new DateTime(2026, 1, 2, 3, 4, 5));
            Check(first == "settings.json.bad-20260102-030405" && second == "settings.json.bad-20260102-030405-2" &&
                File.ReadAllText(Path.Combine(folder, first)) == broken && File.ReadAllText(path) == broken,
                "A bad settings file is copied to a time-stamped backup that never overwrites an earlier one, and the original stays");

            File.Delete(path);
            Check(file.BackUpBadFile() is null && file.Load() == AppSettings.FreshDefaults, "A missing file has nothing to back up and loads as a fresh install");

            Write(broken);
            using var window = new MainWindow(connectOnShow: false);
            window.HandleSettingsLoadFailure(file, new System.Text.Json.JsonException("test"));
            Check(window.DriverSetupAttemptedNow && !window.SettingsSaveBlockedNow && window.PanelStateNow.Status == "Could not load settings. Using defaults." &&
                Directory.EnumerateFiles(folder, "settings.json.bad-*").Count() == 3,
                "After a failed load the start counts as not the first, the notice shows and a backup exists");

            using var locked = new MainWindow(connectOnShow: false);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                locked.HandleSettingsLoadFailure(file, new IOException("test"));
            Check(locked.DriverSetupAttemptedNow && locked.SettingsSaveBlockedNow && locked.PanelStateNow.Status == "Could not load settings. Nothing is saved.",
                "When the backup copy fails, nothing is saved this session");

            // The start after a failed load uses the fresh-install values (Space Drag, accent colours), not the window's field initialisers, and still counts as not the first start.
            Write(broken);
            using var failedStart = new MainWindow(connectOnShow: false);
            failedStart.ApplySavedForTest(AppSettings.FreshDefaults with { Mode = TeleportMode.Teleport, AccentColor1 = 0x123456 });
            failedStart.StartFromFailedLoad(file, new System.Text.Json.JsonException("test"));
            Check(failedStart.PanelStateNow.Mode == AppSettings.FreshDefaults.Mode && failedStart.SettingsNow.AccentColor1 == AppSettings.FreshDefaults.AccentColor1 &&
                failedStart.DriverSetupAttemptedNow && failedStart.PanelStateNow.Status == "Could not load settings. Using defaults.",
                "After a failed load the window starts with the fresh-install values and the start still counts as not the first");
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Per-point travel times stay "not set" until a Time cell is edited, non-smooth playback uses them, and saving a known slot does not rescan the folder.</summary>
    private static void PatternTimeChecks()
    {
        string path = Path.Combine(Path.GetTempPath(), "ovr-time-checks-" + Guid.NewGuid().ToString("N") + ".json");
        string otherPath = Path.ChangeExtension(path, null) + "-other.json";
        try
        {
            var plain = new SavedPattern([Vector3.UnitX, Vector3.UnitZ], 100);
            var added = plain.AppendPoint();
            Check(Enumerable.Range(0, 3).All(i => added.RawTravelTime(i) is null) &&
                (added with { IntervalMs = 220 }).TravelTimeAt(0) == 220 && (added with { IntervalMs = 220 }).TravelTimeAt(2) == 220 &&
                (added with { IntervalMs = 220 }).CellText(1, 6) == "220",
                "Add point keeps untouched travel times unset, so they follow the Interval stepper");
            var timed = new SavedPattern([Vector3.UnitX, Vector3.UnitZ], 70) { TravelTimesMs = [100, 300] }.AppendPoint();
            Check(timed.RawTravelTime(0) == 100 && timed.RawTravelTime(1) == 300 && timed.RawTravelTime(2) is null && timed.TravelTimeAt(2) == 70,
                "Add point keeps saved travel times and leaves the new point unset");

            var edited = plain with { EditedValues = [[1, null, 0, null, null, null, null], [0, null, 1, null, null, null, 250]] };
            Check(edited.RawTravelTime(0) is null && edited.RawTravelTime(1) == 250 && edited.TravelTimeAt(0) == 100 && edited.TravelTimeAt(1) == 250,
                "Only an edited Time cell is stored; the other points use the interval");
            var run = new CustomPlayback(edited);
            run.TakePoint(0);
            Check(!run.Due(249) && run.Due(250), "Jump playback waits the Time of the next point (250) before jumping to it");
            run.TakePoint(250);
            Check(!run.Due(349) && run.Due(350), "Jump playback wraps around to point 0, whose unset Time follows the interval (100)");

            // Jump mode: a point's Time is the wait before jumping to it; with Repeat off the last point ends the run.
            var jumpTimed = new CustomPlayback(plain with { Repeat = false, EditedValues = [[1, null, 0, null, null, null, 500], [0, null, 1, null, null, null, 200]] });
            jumpTimed.TakePoint(0);
            Check(!jumpTimed.Due(199) && jumpTimed.Due(200) && jumpTimed.TakePoint(200).Index == 2 && jumpTimed.Finished,
                "Jump playback: the second point's Time (200) is the wait before it, the first point's Time is not used at the start");

            // Bad files: a locked or invalid pattern file and a corrupt legacy file never block the other patterns or get deleted.
            string badPath = Path.Combine(Path.GetTempPath(), $"space-teleporter-bad-{Guid.NewGuid():N}.json");
            string badFolder = Path.ChangeExtension(badPath, null);
            try
            {
                var badLibrary = new PatternLibrary(badPath);
                badLibrary.Save(1, plain with { Name = "Good" });
                File.WriteAllText(Path.Combine(badFolder, "Short yaws.json"), "{\"Points\":[{\"X\":0,\"Y\":0,\"Z\":0},{\"X\":1,\"Y\":0,\"Z\":0}],\"IntervalMs\":100,\"Yaws\":[0.0]}");
                File.WriteAllText(Path.Combine(badFolder, "Bad row.json"), "{\"Points\":[{\"X\":0,\"Y\":0,\"Z\":0}],\"IntervalMs\":100,\"EditedValues\":[[1,2]]}");
                string lockedFile = Path.Combine(badFolder, "Locked.json");
                File.WriteAllText(lockedFile, "{}");
                File.WriteAllText(Path.Combine(badFolder, "Far away.json"), "{\"Points\":[{\"X\":0,\"Y\":0,\"Z\":0},{\"X\":1E+30,\"Y\":0,\"Z\":0}],\"IntervalMs\":100}");
                using (new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var readBad = new PatternLibrary(badPath).Read();
                    Check(readBad.Count == 1 && readBad.Values.Single().Name == "Good",
                        "Read skips invalid (also points beyond 100000) and locked pattern files and still lists the good ones");
                }
                File.WriteAllText(badPath, "{ not json");
                var afterCorrupt = new PatternLibrary(badPath).Read();
                Check(afterCorrupt.Count == 1 && !File.Exists(badPath) && Directory.EnumerateFiles(Path.GetDirectoryName(badPath)!, Path.GetFileName(badPath) + ".corrupt.*").Any() &&
                    File.Exists(Path.Combine(badFolder, "Short yaws.json")),
                    "A corrupt legacy patterns file is renamed and the folder patterns still load; no pattern file is deleted");
                File.WriteAllText(badPath, "{\"1\":null}");
                Check(new PatternLibrary(badPath).Read().Count == 1, "A null legacy entry is skipped");
                File.WriteAllText(badPath, "{\"1\":null}");
                using (new FileStream(badPath, FileMode.Open, FileAccess.Read, FileShare.None))
                    Check(new PatternLibrary(badPath).Read().Count == 1 && File.Exists(badPath), "A locked legacy patterns file does not stop Read; the folder patterns still load");
            }
            finally
            {
                if (Directory.Exists(badFolder)) Directory.Delete(badFolder, true);
                foreach (string leftover in Directory.EnumerateFiles(Path.GetDirectoryName(badPath)!, Path.GetFileName(badPath) + "*")) File.Delete(leftover);
            }

            // A file Read skips (invalid now) keeps no slot: a new recording on that slot number must not delete or overwrite it.
            string skipPath = Path.Combine(Path.GetTempPath(), $"space-teleporter-skip-{Guid.NewGuid():N}.json");
            string skipFolder = Path.ChangeExtension(skipPath, null);
            try
            {
                var skipLibrary = new PatternLibrary(skipPath);
                skipLibrary.Save(1, plain with { Name = "Keep A" });
                skipLibrary.Save(2, plain with { Name = "Keep B" });
                skipLibrary.Read();
                string skippedFile = Path.Combine(skipFolder, skipLibrary.KeyOf(2)!);
                File.WriteAllText(skippedFile, "{ broken");
                skipLibrary.Read();
                skipLibrary.Save(2, plain with { Name = "New recording" });
                skipLibrary.Save(3, plain with { Name = "Keep B" }); // same name as the skipped file: must pick another file name
                Check(File.Exists(skippedFile) && File.ReadAllText(skippedFile) == "{ broken" && skipLibrary.Read().Count == 3,
                    "A skipped pattern file keeps its content when a new recording takes its old slot number");
            }
            finally
            {
                if (Directory.Exists(skipFolder)) Directory.Delete(skipFolder, true);
                foreach (string leftover in Directory.EnumerateFiles(Path.GetDirectoryName(skipPath)!, Path.GetFileName(skipPath) + "*")) File.Delete(leftover);
            }

            // A pattern saved by an older version (times written into every row) loads and plays as before.
            var library = new PatternLibrary(path);
            library.Save(1, plain with { Name = "Old", EditedValues = [[1, null, 0, null, null, null, 100], [0, null, 1, null, null, null, 100]] });
            // Save stamps the format marker; take it off again so the file looks like one an older version wrote.
            string oldFile = Directory.EnumerateFiles(Path.ChangeExtension(path, null), "*.json").Single();
            string stamped = File.ReadAllText(oldFile);
            File.WriteAllText(oldFile, stamped.Replace("\"TimesVersion\": 2", "\"TimesVersion\": 0"));
            var old = new PatternLibrary(path).Load(1);
            Check(old is not null && old.TravelTimeAt(0) == 100 && old.TravelTimeAt(1) == 100 && old.RawTravelTime(1) is null &&
                (old with { IntervalMs = 240 }).TravelTimeAt(0) == 240 && (old with { IntervalMs = 240 }).TravelTimeAt(1) == 240,
                "A pattern saved with every time frozen to the interval loads with the times unset, so the Interval stepper works again");
            var oldRun = new CustomPlayback(old! with { IntervalMs = 240 });
            oldRun.TakePoint(0);
            Check(!oldRun.Due(239) && oldRun.Due(240), "Playback of such an old pattern follows the Interval stepper");
            var other = new PatternLibrary(otherPath);
            other.Save(1, plain with { Name = "Mixed", EditedValues = [[1, null, 0, null, null, null, 100], [0, null, 1, null, null, null, 250]] });
            other.Save(2, plain with { Name = "Smooth times", TravelTimesMs = [100, 100], EditedValues = [[1, null, 0, null, null, null, 100], [0, null, 1, null, null, null, 100]] });
            var mixed = new PatternLibrary(otherPath).Load(1);
            var saved = new PatternLibrary(otherPath).Load(2);
            Check(mixed is not null && mixed.RawTravelTime(0) == 100 && mixed.RawTravelTime(1) == 250 && saved is not null && saved.RawTravelTime(1) == 100,
                "A pattern with a different time, or with saved travel times, keeps its times");

            // A frozen old pattern whose Interval was changed later is migrated too; a Time typed in the new version that equals the Interval stays (the marker).
            string oldPath = Path.ChangeExtension(path, null) + "-marker.json";
            try
            {
                var marker = new PatternLibrary(oldPath);
                var rows = new float?[][] { [1, null, 0, null, null, null, 100], [0, null, 1, null, null, null, 100] };
                marker.Save(1, plain with { Name = "Frozen later", IntervalMs = 240, EditedValues = rows });
                marker.Save(2, plain with { Name = "Typed", IntervalMs = 100, EditedValues = rows });
                string frozenFile = Directory.EnumerateFiles(Path.ChangeExtension(oldPath, null), "*.json").Single(f => Path.GetFileName(f).StartsWith("Frozen", StringComparison.OrdinalIgnoreCase));
                File.WriteAllText(frozenFile, File.ReadAllText(frozenFile).Replace("\"TimesVersion\": 2", "\"TimesVersion\": 0"));
                var reloaded = new PatternLibrary(oldPath).Read().Values.ToDictionary(p => p.Name!);
                Check(reloaded["Frozen later"].RawTravelTime(0) is null && reloaded["Frozen later"].TravelTimeAt(1) == 240 &&
                    reloaded["Typed"].RawTravelTime(0) == 100 && reloaded["Typed"].RawTravelTime(1) == 100,
                    "A frozen old pattern is migrated even when its Interval changed later; a pattern with the format marker keeps its times");
            }
            finally
            {
                string markerFolder = Path.ChangeExtension(oldPath, null);
                if (Directory.Exists(markerFolder)) Directory.Delete(markerFolder, true);
            }

            // Saving a slot whose file is known does not scan the folder again; a new name still renames the file.
            library.Save(2, new SavedPattern([Vector3.UnitX], 100, "Second"));
            int reads = library.ReadCount;
            for (int i = 0; i < 20; i++) library.Save(2, new SavedPattern([Vector3.UnitX], 100 + i, "Second"));
            Check(library.ReadCount == reads && library.Load(2) is { IntervalMs: 119, Name: "Second" } &&
                Directory.EnumerateFiles(Path.ChangeExtension(path, null), "*.json").Count() == 2,
                "Saving a known slot does not read every pattern file again");
            library.Save(2, new SavedPattern([Vector3.UnitX], 100, "Renamed"));
            var names = new PatternLibrary(path).Read().Values.Select(p => p.Name).Order().ToArray();
            Check(names.SequenceEqual(["Old", "Renamed"]) && Directory.EnumerateFiles(Path.ChangeExtension(path, null), "*.json").Count() == 2,
                "Saving a known slot under a new name renames its file");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            string folder = Path.ChangeExtension(path, null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            string otherFolder = Path.ChangeExtension(otherPath, null);
            if (Directory.Exists(otherFolder)) Directory.Delete(otherFolder, true);
        }
    }

    private static void SettingsChecks(string savedPath, PanelState panel, SavedPattern draft, Vector3 placed, Vector3 recordedPosition)
    {
        SettingsLoadFailureChecks();
        AppHardeningChecks();
        try
        {
            File.WriteAllText(savedPath, """{"1":{"Points":[{"X":1,"Y":2,"Z":3}],"IntervalMs":110}}""");
            var library = new PatternLibrary(savedPath);
            var timed = new SavedPattern([Vector3.UnitX, Vector3.UnitX * 3], 70)
                { Repeat = false, SmoothTransition = true, TravelTimesMs = [100, 300] };
            library.Save(4, timed);
            Check(library.Load(4) is { SmoothTransition: true, TravelTimesMs: [100, 300] },
                "Custom travel times and movement mode persist");
            var timedRun = new CustomPlayback(timed);
            var origin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
            Check(timedRun.Sample(0, origin, origin).Point == Vector3.UnitX &&
                !timedRun.Sample(100, origin, origin).Complete &&
                timedRun.Sample(150, origin, origin).Point == Vector3.UnitX * 2 &&
                timedRun.Sample(300, origin, origin).Complete,
                "Smooth custom playback uses the destination's travel time and finishes on arrival");
            var flip = new CustomPlayback(timed with
            {
                EditedValues = [[1, null, 0, 0, 60, 0, 100], [3, null, 0, 180, 60, 180, 300]]
            });
            flip.Sample(0, origin, origin);
            Check(MathF.Abs(flip.Sample(150, origin, origin).Angles.X - MathF.PI / 2) < .001f,
                "Smooth custom playback pitches through vertical instead of turning sideways");
            var editedPanel = panel with { Mode = TeleportMode.Custom, Custom = panel.Custom with
                { Selected = 0, EditScroll = 0, Pattern = timed } };
            Check(DashboardPanel.HitTest(Centre(DashboardPanel.PointCellBounds(0, 0, 0)), editedPanel) == DashboardAction.PointCell &&
                DashboardPanel.HitTest(Centre(DashboardPanel.PointCellBounds(1, 1, 0)), editedPanel) ==
                    DashboardAction.PointCell + DashboardPanel.PointColumns + 1 &&
                timed.CellText(0, 1) == "-" && timed.CellText(0, 5) == "-",
                "Numbered point rows expose editable cells and show absent values as dashes");
            // The point table scrolls by pixels: cells hit at their scrolled position, clipped to the table; Add point sits above the table, Cancel and Save under it.
            var bigPattern = new SavedPattern(Enumerable.Range(0, 20).Select(i => new Vector3(i, 0, 0)).ToArray(), 100);
            var bigPanel = editedPanel with { Custom = editedPanel.Custom with { Pattern = bigPattern } };
            int tableMax = DashboardPanel.PointScrollMax(20), tableArea = DashboardPanel.PointListBounds.Height;
            int rowStep = DashboardPanel.PointCellBounds(1, 0, 0).Y - DashboardPanel.PointCellBounds(0, 0, 0).Y, rowHeight = DashboardPanel.PointCellBounds(0, 0, 0).Height;
            var bigScrolled = bigPanel with { Custom = bigPanel.Custom with { EditScroll = tableMax - 14 } };
            int Cell(int index) => (int)DashboardAction.PointCell + index * DashboardPanel.PointColumns;
            Point CellAt(int index, int scroll = 0) => Centre(DashboardPanel.PointCellBounds(index, 0, scroll));
            var tableArea0 = DashboardPanel.PointListBounds;
            var tableThumb = DashboardPanel.PointScrollThumb(0, 20);
            var bigTargets = PanelTargets(bigPanel);
            Rectangle BigTarget(DashboardAction action) => bigTargets.Where(t => t.Action == action).Select(t => t.Bounds).FirstOrDefault();
            var addPoint = BigTarget(DashboardAction.AddPoint);
            var cancelPoint = BigTarget(DashboardAction.CancelPointEdit);
            var savePoints = BigTarget(DashboardAction.DonePoints);
            var scrollBar = BigTarget(DashboardAction.PointScroll);
            int cutTop = tableArea0.Top + 3, cutBottom = tableArea0.Bottom - 3, cellX = CellAt(0).X;
            // Independent of the formula: tableMax is the first scroll at which the last row (19) sits inside the table, so one less leaves it cut off.
            Check(tableMax > 0 && DashboardPanel.PointCellBounds(19, 0, tableMax).Bottom <= tableArea0.Bottom && DashboardPanel.PointCellBounds(19, 0, tableMax - 1).Bottom > tableArea0.Bottom,
                "The point table's scroll range ends exactly where its last row is fully visible");
            Check(tableMax == 20 * rowStep - 6 - tableArea && tableMax > 0 && DashboardPanel.PointScrollMax(7) == 0 &&
                (int)DashboardPanel.HitTest(CellAt(0), bigPanel) == Cell(0) &&
                (int)DashboardPanel.HitTest(CellAt(7), bigPanel) == Cell(7) &&
                DashboardPanel.HitTest(new Point(cellX, tableArea0.Bottom + 1), bigPanel) == DashboardAction.None &&
                !addPoint.IsEmpty && addPoint.Bottom <= tableArea0.Top && DashboardPanel.HitTest(Centre(addPoint), bigPanel) == DashboardAction.AddPoint &&
                !cancelPoint.IsEmpty && !savePoints.IsEmpty && cancelPoint.Top >= tableArea0.Bottom && savePoints.Top >= tableArea0.Bottom && cancelPoint.Right <= savePoints.Left &&
                DashboardPanel.HitTest(Centre(cancelPoint), bigPanel) == DashboardAction.CancelPointEdit &&
                DashboardPanel.HitTest(Centre(savePoints), bigPanel) == DashboardAction.DonePoints &&
                scrollBar == DashboardPanel.PointScrollTrack && DashboardPanel.HitTest(Centre(scrollBar), bigPanel) == DashboardAction.PointScroll &&
                !HasTarget(editedPanel, DashboardAction.PointScroll) &&
                (int)DashboardPanel.HitTest(new Point(cellX, cutBottom), bigScrolled) == Cell(19) &&
                (int)DashboardPanel.HitTest(new Point(cellX, cutTop), bigScrolled) == Cell(11) &&
                DashboardPanel.HitTest(new Point(cellX, tableArea0.Top - 3), bigScrolled) == DashboardAction.None &&
                DashboardPanel.HitTarget(new PointF(cellX, cutTop), bigScrolled).Bounds.Top == tableArea0.Top &&
                (int)DashboardPanel.HitTest(CellAt(19, tableMax), bigPanel with { Custom = bigPanel.Custom with { EditScroll = 99999 } }) == Cell(19),
                "The point table scrolls by pixels: cells hit at their scrolled position and clipped at the table edges, Add point sits above the table and Cancel and Save under it");
            Check(tableThumb.Top == DashboardPanel.PointScrollTrack.Top && tableThumb.Height < DashboardPanel.PointScrollTrack.Height &&
                DashboardPanel.PointScrollThumb(tableMax, 20).Bottom == DashboardPanel.PointScrollTrack.Bottom &&
                DashboardPanel.PointScrollToShow(19, 0, 20) == tableMax && DashboardPanel.PointScrollToShow(0, tableMax, 20) == 0 &&
                DashboardPanel.PointScrollToShow(5, 0, 20) == 0 && DashboardPanel.PointScrollToShow(8, 0, 20) == 8 * rowStep + rowHeight - tableArea,
                "The point table thumb is proportional and edited or added points scroll into view");
            {
                // Shared scroll helper: eased glide, list drag only past 6 px (smaller moves stay clicks), thumb drag, wheel.
                var scroll = new SmoothScroll();
                var track = new Rectangle(0, 0, 14, 400);
                scroll.To(100, 500, false);
                scroll.PressList(false, 200);
                scroll.Move(false, 204, track, 100, 500);
                bool smallMove = scroll.Offset == 100 && !scroll.Release(false);
                scroll.PressList(false, 200);
                scroll.Move(true, 150, track, 100, 500);
                bool otherPointerIgnored = scroll.Offset == 100;
                scroll.Move(false, 180, track, 100, 500);
                bool listDrag = scroll.Offset == 120 && scroll.Release(false) && !scroll.Release(false);
                scroll.PressThumb(false, 50, new Rectangle(0, 40, 14, 100), track, 500);
                scroll.Move(false, 150, track, 100, 500);
                bool thumbDrag = MathF.Abs(scroll.Offset - 500 * 140f / 300) < .01f && scroll.Release(false);
                scroll.To(0, 500, false);
                scroll.PressThumb(false, 300, new Rectangle(0, 0, 14, 100), track, 500);
                bool glides = scroll.Offset == 0 && scroll.Target > 300;
                System.Threading.Thread.Sleep(SmoothScroll.GlideMs + 40);
                scroll.Advance(500);
                bool glided = scroll.Offset > 300 && scroll.Offset == scroll.Target;
                scroll.Wheel(120, 500);
                bool wheel = scroll.Target == scroll.Offset - SmoothScroll.WheelPixels;
                scroll.To(900, 500, false);
                scroll.Advance(200);
                Check(smallMove && otherPointerIgnored && listDrag && thumbDrag && glides && glided && wheel && scroll.Offset == 200,
                    "Smooth scrolling glides on track clicks and the wheel, drags with the thumb or the list past 6 px, and stays in range");
            }
            var onePass = new CustomPlayback(draft with { RandomOrder = true, Repeat = false });
            Check(onePass.TakePoint(0).Index != onePass.TakePoint(70).Index && onePass.Finished && !onePass.Due(140),
                "A shuffled single pass visits every point once and stops");
            var single = new CustomPlayback(new SavedPattern([placed], 10) { RandomOrder = true });
            Check(single.TakePoint(0).Index == 1 && !single.Due(9) && single.Due(10), "Single-point random repeat");
            Check(library.Load(1) is { Repeat: true, RandomOrder: false, IntervalMs: 110 }, "Legacy patterns repeat sequentially");
            library.Save(1, draft with { IntervalMs = 10, Repeat = false, RandomOrder = true });
            library.Save(2, new SavedPattern([Vector3.UnitZ], 100));
            SavedPattern? loaded = new PatternLibrary(savedPath).Read().Values.Single(p => p.IntervalMs == 10);
            Check(loaded is { Repeat: false, RandomOrder: true } && loaded.IntervalMs == 10 && loaded.Points.SequenceEqual(draft.Points),
                "Pattern slots persist the points and interval without overwriting other slots");
            library.Save(3, new SavedPattern([recordedPosition], 100, "Test pattern", [1.5f]));
            Check(library.Load(3) is { Name: "Test pattern", Yaws: [1.5f], UseRecordedHeight: true }, "Named patterns retain their heading");
            library.Save(3, library.Load(3)! with { UseRecordedHeight = false });
            Check(library.Load(3) is { UseRecordedHeight: false, Yaws: [1.5f] }, "Height off persists independently of rotation");
            library.Delete(3);
            Check(library.Load(3) is null && library.Load(1) is not null, "Deleting one pattern preserves other patterns");
            PatternTimeChecks();

            var preferences = new SettingsFile(savedPath + ".settings.json");
            Check(preferences.Load() == AppSettings.FreshDefaults, "Missing settings use the fresh-install defaults");
            var changed = new AppSettings
            {
                Mode = TeleportMode.Custom, Enabled = false, Circle = new(8.25m, 16, 10, true),
                SpaceDrag = new DragControls(20.75m) { AccelerationStrength = 8.25m },
                SpaceTurn = new(false, 15.25m), StartMinimized = true, CloseToTray = true, MinimizeToTray = true, ShowCoordinates = false, CustomPatternLockHeight = true, CustomPatternSaveRotation = false, CustomPatternSaveHeight = false,
                SpaceDragBrakeStrength = 20, SpaceDrag3DBrakeStrength = 45, FlightGravity = 30, FlightResistance = 40, SpaceDragGravity = 5, SpaceDragResistance = 80,
                FlightRotationSmoothing = 70, DirectFlight = true, IdleBobbing = true, BobbingIntensity = 12, BobbingTimeTenths = 31, FlightBoostSpeed = 25m, SharedCeilingCm = 5000, AustralianMode = true, FlightPitchOffset = 12, FlightYawOffset = -8, FlightDirectionLineCm = 65, WindowPosition = new Point(-420, 135),
                WristMenu = WristMenuHand.Right, WristMenuSizePercent = 120
            };
            preferences.Save(changed);
            Check(new SettingsFile(savedPath + ".settings.json").Load() == changed,
                "Mode, switches and numeric preferences survive a reload");
            Check(preferences.Load() is { WristMenu: WristMenuHand.Right, WristMenuSizePercent: 120 } &&
                AppSettings.FreshDefaults.WristMenu == WristMenuHand.Off, "The wrist menu is off by default and its hand and size persist");
            var movedWrist = WristMenu.DefaultPose(WristMenuHand.Right).Translate(new Vector3(.01f, .02f, -.03f));
            preferences.Save(changed with { WristMenuRightPose = WristMenu.ToArray(movedWrist) });
            Check(WristMenu.Sanitize(preferences.Load().WristMenuRightPose) is Matrix34 reloadedWrist && reloadedWrist.Matches(movedWrist) &&
                WristMenu.Sanitize([1, 2, 3]) is null && WristMenu.Sanitize(null) is null,
                "A moved wrist menu position survives a reload and bad positions fall back to the default");

            // "Reset settings" restores every WristMenu* setting (including ones added later) but keeps the chosen hand.
            var customizedWrist = changed with
            {
                WristMenu = WristMenuHand.Left, WristMenuSizePercent = 10, WristMenuTransparency = 70, WristMenuHideAngle = 45,
                WristMenuLeftPose = WristMenu.ToArray(movedWrist), WristMenuRightPose = WristMenu.ToArray(movedWrist),
                WristMenuPointedTransparency = 35, WristMenuOutlineAlwaysVisible = false, WristMenuHiddenModes = [TeleportMode.Flight], WristMenuOrder = ["Custom", "Flight"], WristMenuShownPatterns = ["a.json"],
                WristMenuColumns = 6, WristMenuRows = 3, WristMenuSlots = ["Flight", null, "toggle:Walls", null, null, null, null, null, null, null, null, null, null, null, null, null, null, "Custom"]
            };
            preferences.Save(customizedWrist);
            preferences.Save(customizedWrist with { WristMenuPointedTransparency = 0, WristMenuHiddenModes = [TeleportMode.Sweep, TeleportMode.Custom] });
            Check(preferences.Load() is { WristMenuPointedTransparency: 0, WristMenuPointedVisibility: null, WristMenuSolidWhenPointed: null, WristMenuHiddenModes: [TeleportMode.Sweep, TeleportMode.Custom] } &&
                AppSettings.FreshDefaults is { WristMenuPointedTransparency: 10, WristMenuPointedVisibility: null, WristMenuSolidWhenPointed: null, WristMenuHiddenModes: null },
                "Wrist menu mode selection survives a reload; defaults show every mode and 10% transparency when pointed at");
            // Old files convert once: solid flag, then visibility (0 = Off), a file with the new value is only limited, none = the default 10 (limited to Transparency).
            string settingsFile = savedPath + ".settings.json";
            int LoadPointed(string json) { File.WriteAllText(settingsFile, json); return preferences.Load().WristMenuPointedTransparency; }
            Check(LoadPointed("""{"WristMenuSolidWhenPointed":true,"WristMenuTransparency":40}""") == 0 && LoadPointed("""{"WristMenuSolidWhenPointed":false,"WristMenuTransparency":40}""") == 40 &&
                LoadPointed("{}") == 10 && LoadPointed("""{"WristMenuTransparency":40}""") == 10 && LoadPointed("""{"WristMenuTransparency":4}""") == 4 &&
                LoadPointed("""{"WristMenuPointedVisibility":80,"WristMenuTransparency":40}""") == 20 && LoadPointed("""{"WristMenuPointedVisibility":40,"WristMenuTransparency":40}""") == 40 &&
                LoadPointed("""{"WristMenuPointedVisibility":20,"WristMenuTransparency":40}""") == 40 && LoadPointed("""{"WristMenuPointedVisibility":100,"WristMenuTransparency":40}""") == 0 &&
                LoadPointed("""{"WristMenuPointedVisibility":0,"WristMenuTransparency":40}""") == 40 && LoadPointed("""{"WristMenuPointedVisibility":0}""") == 50 &&
                LoadPointed("""{"WristMenuPointedVisibility":85}""") == 15,
                "Old pointed-at settings convert once: solid = 0, not solid or Off = Transparency, visibility v = 100 - v limited to Transparency");
            Check(LoadPointed("""{"WristMenuPointedTransparency":30,"WristMenuPointedVisibility":80,"WristMenuTransparency":40}""") == 30 &&
                LoadPointed("""{"WristMenuPointedTransparency":30,"WristMenuSolidWhenPointed":false,"WristMenuTransparency":40}""") == 30 &&
                LoadPointed("""{"WristMenuPointedTransparency":0,"WristMenuPointedVisibility":10,"WristMenuTransparency":40}""") == 0 &&
                LoadPointed("""{"WristMenuPointedTransparency":70,"WristMenuTransparency":40}""") == 40 && LoadPointed("""{"WristMenuPointedTransparency":-3,"WristMenuTransparency":40}""") == 0,
                "A file with the new pointed-at transparency is only limited to 0..Transparency, never converted again");
            preferences.Save(changed with { WristMenuTransparency = 70, WristMenuPointedTransparency = 60 });
            string saved = File.ReadAllText(settingsFile);
            Check(!saved.Contains("WristMenuSolidWhenPointed") && !saved.Contains("WristMenuPointedVisibility") && preferences.Load().WristMenuPointedTransparency == 60 && LoadPointed(saved) == 60,
                "The old pointed-at settings are never written again and the new one round-trips");
            Check(WristMenu.LimitPointed(50, 40) == 40 && WristMenu.LimitPointed(-5, 40) == 0 && WristMenu.LimitPointed(20, 40) == 20 &&
                MainWindow.PercentStep(40, true, 5, 0, 40) == 40 && MainWindow.PercentStep(40, false, 5, 0, 40) == 35 &&
                MainWindow.PercentStep(10, false, 5, 0, 100) == 9 && MainWindow.PercentStep(5, true, 5, 0, 100) == 6 && MainWindow.PercentStep(9, true, 5, 0, 100) == 10 &&
                MainWindow.PercentStep(10, true, 5, 0, 100) == 15 && MainWindow.PercentStep(1, false, 5, 0, 100) == 0 && MainWindow.PercentStep(0, false, 5, 0, 100) == 0,
                "The pointed stepper goes 1% below 10%, then 5%, from 0 up to the Transparency value");
            preferences.Save(customizedWrist);
            Check(preferences.Load() is { WristMenuSizePercent: 10, WristMenuTransparency: 70, WristMenuHideAngle: 45 },
                "Wrist menu size down to 10%, transparency and hide angle survive a reload");
            Check(preferences.Load() is { FlightDirectionLineCm: 65 } && new AppSettings().FlightDirectionLineCm is null && new AppSettings().ShowFlightDirectionLine is null,
                "The flight direction line length survives a reload; old files without it fall back to the old on/off setting");
            var wristReset = WristMenuSettings.Reset(customizedWrist);
            bool everyWristSettingReset = true;
            foreach (var property in typeof(AppSettings).GetProperties())
            {
                if (!property.Name.StartsWith("WristMenu", StringComparison.Ordinal)) continue;
                object? expected = property.Name == nameof(AppSettings.WristMenu) ? WristMenuHand.Left : property.GetValue(AppSettings.FreshDefaults);
                everyWristSettingReset &= Equals(property.GetValue(wristReset), expected);
            }
            Check(everyWristSettingReset && wristReset.Mode == customizedWrist.Mode && wristReset.FlightSpeed == customizedWrist.FlightSpeed,
                "Reset settings restores every wrist menu setting, keeps the chosen controller and leaves other settings alone");
            preferences.Save(changed with { Mode = TeleportMode.SpaceDrag, SpaceDrag = new(2) });
            Check(preferences.Load() == changed with { Mode = TeleportMode.SpaceDrag, SpaceDrag = new(2) },
                "Saving again replaces the stored settings");
            File.WriteAllText(savedPath + ".settings.json", """{"Drag":{"Multiplier":2.75,"Accelerate":true}}""");
            Check(preferences.Load() is { FlightRotationSmoothing: 0 } legacy && legacy.SpaceDrag == new DragControls(2.75m),
                "Settings without acceleration strength load at 0x");
            preferences.Save(changed with { WristMenuOutlineAlwaysVisible = false });
            bool outlineSaved = preferences.Load() is { WristMenuOutlineAlwaysVisible: false };
            File.WriteAllText(savedPath + ".settings.json", "{}");
            Check(outlineSaved && preferences.Load().WristMenuOutlineAlwaysVisible && AppSettings.FreshDefaults.WristMenuOutlineAlwaysVisible,
                "Outline always visible is on by default and for old settings files, and its choice survives a reload");
            preferences.Save(changed with { WristMenuButtonBackground = false });
            bool backgroundSaved = preferences.Load() is { WristMenuButtonBackground: false };
            bool backgroundResets = WristMenuSettings.Reset(changed with { WristMenuButtonBackground = false }).WristMenuButtonBackground;
            File.WriteAllText(savedPath + ".settings.json", "{}");
            Check(backgroundSaved && backgroundResets && preferences.Load().WristMenuButtonBackground && AppSettings.FreshDefaults.WristMenuButtonBackground,
                "Wrist menu button background is on by default and for old settings files, its choice survives a reload, and Reset settings turns it back on");
            Check(AppSettings.FreshDefaults.AccentColor1 == InterfaceStyle.DefaultAccentRgb && new AppSettings().AccentColor1 == InterfaceStyle.DefaultAccentRgb &&
                InterfaceStyle.DefaultAccentRgb == 0x6000FF && InterfaceStyle.DefaultAccent2Rgb == 0xCC00FF && AppSettings.FreshDefaults.AccentColor2 == InterfaceStyle.DefaultAccent2Rgb && new AppSettings().AccentColor2 is null,
                "The accent colors default to 6000FF and CC00FF for new installs; unset values keep Color 1 and an automatic Color 2");
            File.WriteAllText(savedPath + ".settings.json", """{"PlaySpaceCenterColor":16777215,"WristMenuHiddenModes":["Sweep"]}""");
            Check(preferences.Load() is { AccentColor1: 0xffffff, WristMenuOrder: null, WristMenuHiddenModes: [TeleportMode.Sweep] },
                "A saved accent and the old hidden-modes list load unchanged; no saved order means the default order");
            preferences.Save(changed with { AccentColor1 = 0x00ff00, WristMenuOrder = ["Custom", "pattern:b.json", "Sweep"], WristMenuShownPatterns = ["b.json"], WristMenuHiddenModes = [TeleportMode.Flight] });
            Check(preferences.Load() is { AccentColor1: 0x00ff00, WristMenuOrder: ["Custom", "pattern:b.json", "Sweep"], WristMenuShownPatterns: ["b.json"], WristMenuHiddenModes: [TeleportMode.Flight] },
                "The accent color and the wrist menu order and visibility survive a reload");
            // The wrist menu grid is saved as columns, rows and one key per cell (null = empty); files from before the grid migrate on load.
            string?[] savedSlots = ["Flight", null, "toggle:Walls", "pattern:b.json", null, "Sweep"];
            string?[] savedWide = ["Flight", WristLayout.SpanMarker, "toggle:Walls", "pattern:b.json", null, "Sweep"];
            preferences.Save(changed with { WristMenuColumns = 3, WristMenuRows = 2, WristMenuSlots = savedWide });
            var reloadedWide = preferences.Load();
            var reloadedWideLayout = WristLayout.Create(WristLayout.Restore(reloadedWide.WristMenuColumns, reloadedWide.WristMenuRows, reloadedWide.WristMenuSlots, null, null, null).Slots, 3, 2, [("b.json", "Pattern 2")]);
            Check(reloadedWide.WristMenuSlots!.SequenceEqual(savedWide) && reloadedWideLayout.SpanOfSlot(0) == 2 && reloadedWideLayout.Bounds(0).Width == 460 &&
                reloadedWideLayout.Entries.Count == 4 && reloadedWideLayout.SpanOfSlot(1) == 1,
                "A wide wrist menu button survives a save and reload; slot arrays from before wide buttons load unchanged");
            preferences.Save(changed with { WristMenuColumns = 3, WristMenuRows = 2, WristMenuSlots = savedSlots });
            var reloadedGrid = preferences.Load();
            string gridJson = File.ReadAllText(savedPath + ".settings.json");
            File.WriteAllText(savedPath + ".settings.json", """{"WristMenuOrder":["Custom","pattern:b.json","Sweep"],"WristMenuShownPatterns":["b.json"],"WristMenuHiddenModes":["Fly"]}""");
            var legacyFile = preferences.Load();
            var legacyGrid = WristLayout.Restore(legacyFile.WristMenuColumns, legacyFile.WristMenuRows, legacyFile.WristMenuSlots, legacyFile.WristMenuOrder, legacyFile.WristMenuHiddenModes, legacyFile.WristMenuShownPatterns);
            File.WriteAllText(savedPath + ".settings.json", "{}");
            var emptyFile = preferences.Load();
            var emptyGrid = WristLayout.Restore(emptyFile.WristMenuColumns, emptyFile.WristMenuRows, emptyFile.WristMenuSlots, emptyFile.WristMenuOrder, emptyFile.WristMenuHiddenModes, emptyFile.WristMenuShownPatterns);
            Check(reloadedGrid is { WristMenuColumns: 3, WristMenuRows: 2 } && reloadedGrid.WristMenuSlots!.SequenceEqual(savedSlots) && gridJson.Contains("null") &&
                legacyFile.WristMenuSlots is null && legacyGrid is { Columns: 4, Rows: 2 } &&
                legacyGrid.Slots.SequenceEqual(["pattern:b.json", "Sweep", "SpaceDrag", "SpaceDrag3D", "Teleport", "Circle", null, null]) &&
                emptyGrid is { Columns: 3, Rows: 3 } && emptyGrid.Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                AppSettings.FreshDefaults is { WristMenuColumns: 3, WristMenuRows: 3 } && AppSettings.FreshDefaults.WristMenuSlots!.SequenceEqual(WristLayout.DefaultSlots()),
                "The wrist menu grid survives a reload with its empty cells; old order, hidden modes and shown patterns become the first cells, and no settings mean the default 3 x 3 menu");

            // The built-in defaults (fresh install, an empty file and Reset settings) are the owner's chosen values.
            string?[] ownerSlots = ["SpaceDrag", "SpaceDrag3D", "Flight", "Teleport", "toggle:Walls", "toggle:IdleBobbing", "toggle:DirectWalk", "toggle:Australian", "toggle:Spiderman"];
            File.WriteAllText(savedPath + ".settings.json", "{}");
            var emptyDefaults = preferences.Load();
            var freshDefaults = AppSettings.FreshDefaults;
            var resetDefaults = WristMenuSettings.Reset(customizedWrist);
            var emptyWrist = WristLayout.Restore(emptyDefaults.WristMenuColumns, emptyDefaults.WristMenuRows, emptyDefaults.WristMenuSlots, null, null, null);
            Check(new[] { emptyDefaults, freshDefaults, new AppSettings() }.All(d => d is { FlightTopSpeed: 5m, FlightAcceleration: 0m, FlightRotationSmoothing: 0, FlightBoostSpeed: 10m, FlightPitchOffset: -15, FlightYawOffset: -5,
                    IdleBobbingSaved: false, BobbingIntensitySaved: 10, BobbingTimeTenthsSaved: 60, FlightDirection: DragPivot.RightController, CustomPatternDrag: false, SpaceDrag3DResistanceLocked: true,
                    AustralianFlipMs: 500, AustralianGravityDelayMs: 500, AustralianInvertLeftRight: true, AccentColor1: 6291711, PlaySpaceCenterTransparency: 60, ScalePlaySpaceCenterWithDistance: true, CustomPatternSaveRotation: false,
                    SpaceDragResistance: 99, SpaceDrag3DResistance: 99, AnimatePatterns: false, DriverSetupAttempted: false,
                    WristMenuSizePercent: 70, WristMenuTransparency: 50, WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, WristMenuColumns: 3, WristMenuRows: 3 }) &&
                freshDefaults is { FlightResistance: 80, FlightGravity: 0, SpaceDrag3DGravity: 0, SpaceDragBrakeStrength: 90, SpaceDrag3DBrakeStrength: 90, FlightDirectionLineCm: 15, SpaceDrag3DTurnResistance: 99, AccentColor2: 13369599, WindowPosition: { X: 1278, Y: 648 } } &&
                new AppSettings() is { FlightDirectionLineCm: null, SpaceDrag3DTurnResistance: null, AccentColor2: null, WindowPosition: null, WristMenuSlots: null } && emptyDefaults is { AccentColor2: null, SpaceDrag3DTurnResistance: null, WindowPosition: null } &&
                resetDefaults is { WristMenuHideAngle: 60, WristMenuPointedTransparency: 10 } &&
                freshDefaults.WristMenuSlots!.SequenceEqual(ownerSlots) && emptyWrist.Slots.SequenceEqual(ownerSlots) && resetDefaults.WristMenuSlots!.SequenceEqual(ownerSlots) &&
                resetDefaults.WristMenuSizePercent == 70 && resetDefaults.WristMenuLeftPose is null && resetDefaults.WristMenuRightPose is null &&
                WristMenu.DefaultLeftPose.Length == 12 && WristMenu.DefaultRightPose.Length == 12 &&
                WristMenu.DefaultPose(WristMenuHand.Left).XX == 0.88250923f && WristMenu.DefaultPose(WristMenuHand.Right).TZ == 0.06183994f,
                "Fresh installs, empty settings files and Reset settings all use the owner's default values and wrist menu placement");

            // Debug logging: off by default, saved with the settings, rotates at its size limit and costs nothing while off.
            preferences.Save(changed with { DebugLogging = true });
            Check(preferences.Load().DebugLogging && !AppSettings.FreshDefaults.DebugLogging && !new AppSettings().DebugLogging,
                "Debug logging is off by default and its choice survives a reload");
            string logFolder = Path.ChangeExtension(savedPath, null) + "-logs";
            try
            {
                DebugLog.Configure(logFolder, 2000);
                DebugLog.SetEnabled(false);
                DebugLog.Write("Test", "not written while off");
                Check(!File.Exists(DebugLog.FilePath), "Nothing is logged while debug logging is off");
                DebugLog.SetEnabled(true);
                for (int line = 0; line < 60; line++) DebugLog.Write("Test", $"line {line} " + new string('x', 60));
                long rotatedSize = File.Exists(DebugLog.OldFilePath) ? new FileInfo(DebugLog.OldFilePath).Length : -1;
                long currentSize = new FileInfo(DebugLog.FilePath).Length;
                string currentText = File.ReadAllText(DebugLog.FilePath);
                Check(rotatedSize > 0 && rotatedSize <= 2000 && currentSize > 0 && currentSize <= 2000 && currentText.Contains("line 59") &&
                    System.Text.RegularExpressions.Regex.IsMatch(currentText, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}[+-]\d\d:\d\d \[Test\] line "),
                    $"The debug log rotates to debug.old.log at its size limit and lines carry an ISO timestamp with milliseconds (old {rotatedSize}, current {currentSize})");

                // Two errors that alternate every tick are each written once, not twice per tick.
                DebugLog.Configure(logFolder, 1_000_000);
                for (int tick = 0; tick < 20; tick++)
                {
                    DebugLog.ErrorLimited("Alternating A", new InvalidOperationException("a"));
                    DebugLog.ErrorLimited("Alternating B", new InvalidOperationException("b"));
                }
                string limitedText = File.ReadAllText(DebugLog.FilePath);
                Check(System.Text.RegularExpressions.Regex.Matches(limitedText, "Alternating A:").Count == 1 && System.Text.RegularExpressions.Regex.Matches(limitedText, "Alternating B:").Count == 1,
                    "Errors that alternate are each logged once per 5 seconds");

                // Scrubbing: user name and profile path, any case, also as JSON-escaped or forward-slash paths; other users become <other-user>.
                string scrubbed = LogExport.Scrub(@"open C:\Users\zoe3k\Documents\x.log, C:\\Users\\ZOE3K\\y, C:/Users/Zoe3k/z, owner=zOE3k, other C:\Users\Someone\q",
                    "Zoe3k", [@"C:\Users\Zoe3k"]);
                // Further identifiers: 8.3 and moved profiles, URL-encoded names, OneDrive organization, computer and Steam names,
                // Steam IDs, e-mail, MAC and IP addresses. Loopback, versions, times and words that merely contain a name stay.
                string identifiers = LogExport.Scrub(
                    @"a C:\Users\ZOEJOH~1\AppData b D:\Profiles\zoe.johnson.CORP\x c file:///D:/Profiles/zoe.johnson.CORP/y d C:\Users\zoe%20johnson\z e C:\Users\zoe johnson\w " +
                    @"f C:\Users\Public\p g C:\Users\Default\d h D:\Profiles\zoe.johnson.CORP\OneDrive - Contoso Ltd\Desktop i host DESKTOP-AB12CD connected, desktop-ab12cd.lan " +
                    "j steam user zj_gamer persona ZJ Gamer k 76561198012345678 [U:1:52079950] STEAM_0:1:26039975 l zoe@example.com m 00:1A:2B:3C:4D:5E " +
                    "n 192.168.1.20:27036 10.0.0.5 8.8.8.8 127.0.0.1 0.0.0.0 239.255.255.250 o fe80::1c2d:3e4f:5a6b:7c8d 2001:db8::1 ::1 " +
                    "p SteamVR 2.7.3, Windows 10.0.22635.0, 14:05:09.123, maxzoe johnsonville vr::IVRSystem",
                    "zoe johnson", [@"D:\Profiles\zoe.johnson.CORP", @"C:\Users\ZOEJOH~1"], ["DESKTOP-AB12CD"], ["zj_gamer", "ZJ Gamer"]);
                string expectedIdentifiers =
                    @"a <user>\AppData b <user>\x c file:///<user>/y d C:\Users\<user>\z e C:\Users\<user>\w " +
                    @"f C:\Users\Public\p g C:\Users\Default\d h <user>\OneDrive - <organization>\Desktop i host <computer> connected, <computer>.lan " +
                    "j steam user <steam-user> persona <steam-user> k <steamid> [U:1:<steamid>] STEAM_<steamid> l <email> m <mac> " +
                    "n <lan-ip>:27036 <lan-ip> <ip> 127.0.0.1 0.0.0.0 239.255.255.250 o <ip> <ip> ::1 " +
                    "p SteamVR 2.7.3, Windows 10.0.22635.0, 14:05:09.123, maxzoe johnsonville vr::IVRSystem";
                Check(identifiers == expectedIdentifiers, $"Export scrubbing removes profile variants, other names and addresses but keeps versions and times: {identifiers}");
                Check(LogExport.MaskSerial("LHR-1A2B3C4D") == "LHR-" && LogExport.MaskSerial("VRLINKHMD0123") == "VRLINKHMD" && LogExport.MaskSerial("1WMHH815J01234") == "1WMH" &&
                    LogExport.MaskSerial("") == "" && LogExport.MaskSerial("AB") == "AB",
                    "Headset serials keep only the type prefix (LHR-, VRLINKHMD) in the debug log");
                var (realUser, realProfiles) = LogExport.CurrentUser();
                string realScrubbed = LogExport.Scrub($"{Environment.GetEnvironmentVariable("USERPROFILE")} {Environment.UserName} {Environment.GetEnvironmentVariable("USERPROFILE")?.ToUpperInvariant()}", realUser, realProfiles);
                Check(scrubbed == @"open <user>\Documents\x.log, <user>\\y, <user>/z, owner=<user>, other C:\Users\<other-user>\q" &&
                    (realUser.Length < 3 || !realScrubbed.Contains(realUser, StringComparison.OrdinalIgnoreCase)) && realScrubbed.Contains("<user>"),
                    "Export scrubbing replaces the Windows user name and profile path with <user> in any case");

                // The crash log: written while debug logging is off, scrubbed like the export, starts over past 256 KB and never throws.
                DebugLog.SetEnabled(false);
                DebugLog.Fatal("Test crash", new InvalidOperationException($"at {Environment.GetEnvironmentVariable("USERPROFILE")}\\x by {Environment.UserName}"));
                string crashText = File.Exists(DebugLog.CrashFilePath) ? File.ReadAllText(DebugLog.CrashFilePath) : "";
                File.WriteAllText(DebugLog.CrashFilePath, new string('z', (int)DebugLog.CrashMaxBytes + 10));
                DebugLog.Fatal("Second crash", new InvalidOperationException("again"));
                string restartedText = File.ReadAllText(DebugLog.CrashFilePath);
                string brokenFolder = Path.Combine(logFolder, "broken");
                Directory.CreateDirectory(Path.Combine(brokenFolder, "crash.log")); // a directory where the file should be: the write fails
                DebugLog.Configure(brokenFolder, 1_000_000);
                bool noThrow = true;
                try { DebugLog.Fatal("Cannot write", new InvalidOperationException("x")); }
                catch (Exception) { noThrow = false; }
                DebugLog.Configure(logFolder, 1_000_000);
                Check(!File.Exists(DebugLog.FilePath) || !File.ReadAllText(DebugLog.FilePath).Contains("Test crash"),
                    "A crash is not written to the debug log when debug logging is off");
                Check(crashText.Contains("[Fatal] Test crash") && crashText.Contains("<user>") && (Environment.UserName.Length < 3 || !crashText.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase)) &&
                    restartedText.Contains("Second crash") && restartedText.Length < 2000 && noThrow,
                    "logs\\crash.log is written with debug logging off, without the Windows user name, starts over past 256 KB and never throws");
                DebugLog.SetEnabled(true);

                // The export itself: zip name, files taken, SteamVR logs cut to their last 5 MB, and everything scrubbed.
                string desktop = Path.Combine(logFolder, "desktop"), steam = Path.Combine(logFolder, "steam");
                Directory.CreateDirectory(desktop);
                Directory.CreateDirectory(steam);
                string profileLine = Environment.GetEnvironmentVariable("USERPROFILE") + @"\AppData\steamvr " + Environment.UserName + "\n";
                using (var big = new StreamWriter(Path.Combine(steam, "vrserver.txt")))
                    for (int row = 0; row < 90000; row++) big.Write(profileLine + new string('y', 50) + "\n");
                File.WriteAllText(Path.Combine(steam, "vrmonitor.txt"), profileLine);
                File.WriteAllText(Path.Combine(steam, "readme.txt"), "not a SteamVR log");
                string zipPath = LogExport.Create("system " + profileLine, savedPath + ".settings.json", [], desktop, steam);
                using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
                {
                    var names = zip.Entries.Select(entry => entry.FullName).ToHashSet();
                    string ReadEntry(string name) { using var reader = new StreamReader(zip.GetEntry(name)!.Open()); return reader.ReadToEnd(); }
                    string server = ReadEntry("steamvr/vrserver.txt");
                    Check(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(zipPath), @"^OVR Space Control logs \d{4}-\d\d-\d\d \d{6}\.zip$") && File.Exists(zipPath) && !File.Exists(zipPath + ".tmp") &&
                        names.IsSupersetOf(["system-info.txt", "debug.log", "debug.old.log", "settings.json", "steamvr/vrserver.txt", "steamvr/vrmonitor.txt"]) && !names.Contains("steamvr/readme.txt") &&
                        server.Length > 3_000_000 && server.Length < 5_300_000 && server.StartsWith("[OVR Space Control: only the last 5 MB") &&
                        !server.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !ReadEntry("system-info.txt").Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && server.Contains("<user>"),
                        "The log export zip holds the app logs, settings and SteamVR logs (last 5 MB) with the user name removed");
                }
                File.Delete(zipPath);
            }
            finally
            {
                DebugLog.SetEnabled(false);
                DebugLog.Configure(Path.Combine(AppContext.BaseDirectory, "logs"), DebugLog.DefaultMaxBytes);
                if (Directory.Exists(logFolder)) Directory.Delete(logFolder, true);
            }
        }
        finally
        {
            File.Delete(savedPath);
            File.Delete(savedPath + ".migrated");
            string testFolder = Path.ChangeExtension(savedPath, null);
            if (Directory.Exists(testFolder))
            {
                foreach (string file in Directory.EnumerateFiles(testFolder)) File.Delete(file);
                Directory.Delete(testFolder);
            }
            File.Delete(savedPath + ".settings.json");
        }
    }
}
