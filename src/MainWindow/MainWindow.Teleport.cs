// Main window: pattern list and editor, custom recording, Normal-mode turn, circle/sweep/custom advance.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private void RefreshPatterns()
    {
        var entries = patternLibrary.Read().OrderBy(pair => pair.Key).ToArray();
        patternIds = entries.Select(pair => pair.Key).ToArray();
        patternNames = entries.Select(pair => pair.Value.Name ?? $"Pattern {pair.Key}").ToArray();
        patternKeys = entries.Select(pair => patternLibrary.KeyOf(pair.Key) ?? $"{pair.Key}").ToArray();
        WristPatternList = [.. patternKeys.Zip(patternNames, (key, name) => (key, name))];
        RebuildWristLayout();
        patternPage = Math.Min(patternPage, Math.Max(0, (patternIds.Length - 1) / DashboardPanel.PatternsPerPage));
    }

    private void OpenPattern(int index)
    {
        if (index < 0 || index >= patternIds.Length) return;
        SavePendingPattern(force: true); // Load reads the file, so a change kept in memory must be written first.
        var saved = patternLibrary.Load(patternIds[index]);
        if (saved is null) return;
        SelectMode(TeleportMode.Custom);
        CancelAction();
        selectedPattern = index;
        activePattern = saved with { Name = patternNames[index] };
        naming = confirmDelete = false;
        ready = status = "Ready to play.";
    }

    private void ChangePatternSettings(DashboardAction action, int? resetIntervalMs = null)
    {
        if (activePattern is not { } pattern) return;
        var updated = action switch
        {
            DashboardAction.CustomIntervalDown when resetIntervalMs is int ms => pattern with { IntervalMs = ms },
            DashboardAction.CustomSmooth => pattern with { SmoothTransition = !pattern.SmoothTransition },
            DashboardAction.CustomRepeat => pattern with { Repeat = !pattern.Repeat },
            DashboardAction.CustomOrder => pattern with { RandomOrder = !pattern.RandomOrder },
            DashboardAction.CustomIntervalUp => pattern with { IntervalMs = Math.Min(60000, pattern.IntervalMs + 10) },
            DashboardAction.CustomIntervalDown => pattern with { IntervalMs = Math.Max(10, pattern.IntervalMs - 10) },
            _ => pattern
        };
        if (updated == pattern) return;
        // While a stepper is held the change stays in memory; it is written once when the hold ends (SavePendingPattern).
        if (repeatedStep != DashboardAction.None) patternSavePending = true;
        else patternLibrary.Save(patternIds[selectedPattern], updated);
        if (customPlayback is not null) CancelAction();
        activePattern = updated;
    }

    /// <summary>Writes a pattern change that was only kept in memory during a stepper hold. Waits while a stepper is still held unless <paramref name="force"/> is set.</summary>
    private void SavePendingPattern(bool force = false)
    {
        if (!patternSavePending || (!force && repeatedStep != DashboardAction.None)) return;
        patternSavePending = false;
        if (activePattern is not { } pattern || selectedPattern < 0 || selectedPattern >= patternIds.Length) return;
        try { patternLibrary.Save(patternIds[selectedPattern], pattern); }
        catch (Exception exception)
        {
            ready = status = "Pattern could not be saved.";
            DebugLog.Error("Saving the pattern after a stepper hold failed", exception);
        }
    }

    private void BeginPointInput(int cell, bool inVr)
    {
        if (activePattern is not { } saved || editPoint < 0) return;
        int index = cell / DashboardPanel.PointColumns, field = cell % DashboardPanel.PointColumns;
        if (index >= saved.Points.Length) return;
        if (editingCell is not null) FinishPointInput(pointInput.Visible ? pointInput.Text : null);
        // A cell cut off at the table edge scrolls fully into view first (at once: the text box sits over the final spot).
        pointScroll.To(DashboardPanel.PointScrollToShow(index, pointScroll.Pixels, saved.Points.Length), PointScrollMax, false);
        pointOffsetSeen = pointScroll.Offset;
        editingCell = (index, field);
        cellInTextBox = !inVr;
        string text = saved.CellText(index, field);
        if (inVr)
        {
            if (vr?.ShowNameKeyboard(text, "Point value (number or dash)") != 0)
                FinishPointInput(null);
            return;
        }
        var cellBounds = DashboardPanel.PointCellBounds(index, field, pointScroll.Pixels);
        float sx = screen.Width / (float)DashboardPanel.Width, sy = screen.Height / (float)DashboardPanel.Height;
        pointInput.Bounds = new Rectangle((int)(cellBounds.Left * sx), (int)(cellBounds.Top * sy + 3),
            (int)(cellBounds.Width * sx), pointInput.PreferredHeight);
        pointInput.Text = text;
        pointInput.Show();
        pointInput.Focus();
        pointInput.SelectAll();
    }

    /// <summary>Closes the open point cell. Commits the typed text like the text box does when it loses focus; with the SteamVR keyboard (no text box) it just closes.</summary>
    private void CloseCellInput() => FinishPointInput(cellInTextBox ? pointInput.Text : null);

    private void FinishPointInput(string? text)
    {
        if (editingCell is not { } cell) return;
        editingCell = null;
        cellInTextBox = false;
        pointInput.Hide();
        if (text is null || activePattern is not { } saved) return;
        text = text.Trim();
        if (text == saved.CellText(cell.Point, cell.Field)) return;
        float? value = null;
        if (text.Length > 0 && text != "-")
        {
            var styles = System.Globalization.NumberStyles.Float;
            if ((!float.TryParse(text, styles, System.Globalization.CultureInfo.CurrentCulture, out float number) &&
                !float.TryParse(text, styles, System.Globalization.CultureInfo.InvariantCulture, out number)) ||
                !float.IsFinite(number) || MathF.Abs(number) > 100000)
            {
                ready = status = "Enter a valid number or a dash.";
                RefreshPanel();
                return;
            }
            value = cell.Field == 6 ? Math.Clamp(MathF.Round(number), 10, 60000) : number;
        }

        var rows = Enumerable.Range(0, saved.Points.Length)
            .Select(index => Enumerable.Range(0, DashboardPanel.PointColumns)
                .Select(field => field == 6 ? saved.RawTravelTime(index) : saved.CellValue(index, field)).ToArray()).ToArray();
        rows[cell.Point][cell.Field] = value;
        var points = (Vector3[])saved.Points.Clone();
        if (cell.Field < 3 && value is float coordinate)
            points[cell.Point][cell.Field] = coordinate;
        var updated = saved with { Points = points, EditedValues = rows };
        patternLibrary.Save(patternIds[selectedPattern], updated);
        activePattern = updated;
        pointsChanged = true;
        ready = status = "Point saved.";
        RefreshPanel();
    }

    private void ToggleRecording()
    {
        if (recording)
        {
            if (customPoints.Count == 0) { recording = false; ready = status = "No points captured."; return; }
            SaveRecording();
            return;
        }
        recording = true;
        ready = status = "Recording. Click Reset to capture each point.";
    }

    private void SaveRecording()
    {
        string name = draftName.Trim();
        int id = patternIds.Length == 0 ? 1 : patternIds.Max() + 1;
        if (name.Length == 0) name = $"Pattern {id}";
        Vector3[] points = saveHeight ? customPoints.ToArray() : customPoints.Select(point => point with { Y = 0 }).ToArray();
        patternLibrary.Save(id, new SavedPattern(points, SavedPattern.DefaultIntervalMs, name, saveRotation ? customAngles.Select(angles => angles.Y).ToArray() : null)
        {
            UseRecordedHeight = saveHeight,
            EditedValues = points.Select((point, index) =>
            {
                const float degrees = 180 / MathF.PI;
                var angles = customAngles[index] * degrees;
                return new float?[] { point.X, saveHeight ? point.Y : null, point.Z,
                    saveRotation ? angles.Y : null, saveRotation ? angles.X : null, saveRotation ? angles.Z : null, null };
            }).ToArray()
        });
        RefreshPatterns();
        int index = Array.IndexOf(patternIds, id);
        patternPage = index / DashboardPanel.PatternsPerPage;
        recording = naming = false;
        OpenPattern(index);
        draftName = "";
        customPoints.Clear();
        customAngles.Clear();
        ready = status = "Pattern saved.";
    }

    private void CaptureCustomPoint()
    {
        var head = vr!.RawHeadPose();
        if (!head.Tracked) { ready = status = "Headset tracking is unavailable."; return; }
        if (customPoints.Count == 256) { ready = status = "Recording is full. Finish to save."; return; }
        var standing = space!.StandingPose(head.Matrix);
        customPoints.Add(standing.Position);
        customAngles.Add(PlaySpace.HeadAngles(standing));
        ready = status = $"Captured point {customPoints.Count}.";
    }

    private string NormalLandingStatus() => turnSettings.Enabled
        ? "Turn control active. Action aims again. Reset restores your play space."
        : "Action aims again. Reset resets.";

    private void UpdateSpaceTurn(float stick, float seconds)
    {
        float yaw = turnSettings.Angle(stick, seconds);
        if (yaw == 0) return;
        var head = vr!.RawHeadPose();
        if (head.Tracked) space!.Turn(head.Matrix.Position, yaw);
    }

    private void EndSpaceTurn()
    {
        normalTeleported = false;
        ReleaseTurnSet();
    }

    private void AdvancePattern(long now)
    {
        if (pattern is not { } run || (!run.SmoothTransition && !run.Due(now))) return;
        var head = vr!.RawHeadPose();
        if (!head.Tracked)
        {
            CancelAction();
            ready = status = "Pattern stopped. Headset tracking was lost.";
            return;
        }
        Vector3 landing = run.SmoothTransition ? run.SampleTransition(now, head.Matrix) : run.TakePoint(now);
        space!.JumpInPattern(run.Anchor, run.TransitionHead ?? head.Matrix, landing, run.Center, run.MovesVertically);
        ready = status = mode == TeleportMode.Sweep ? "Sweep running. Press Action to stop." : "Circle running. Press Action to stop.";
    }

    private void AdvanceCustom(long now)
    {
        if (customPlayback is not { } run || (!run.SmoothTransition && !run.Due(now))) return;
        var head = vr!.RawHeadPose();
        if (!head.Tracked)
        {
            CancelAction();
            ready = status = "Pattern stopped. Headset tracking was lost.";
            return;
        }
        Vector3 point;
        float? yaw, pitch, roll;
        int index;
        bool complete;
        var raw = run.TransitionHead ?? head.Matrix;
        var standing = space!.StandingPose(raw);
        if (run.SmoothTransition)
        {
            Vector3 angles;
            (point, angles, index, complete) = run.Sample(now, standing, raw);
            yaw = run.YawAt(index).HasValue ? angles.Y : null;
            pitch = run.AngleAt(index, 4).HasValue ? angles.X : null;
            roll = run.AngleAt(index, 5).HasValue ? angles.Z : null;
        }
        else
        {
            (point, index) = run.TakePoint(now);
            point = run.ResolvePoint(point, index, standing.Position);
            yaw = run.YawAt(index);
            pitch = run.AngleAt(index, 4);
            roll = run.AngleAt(index, 5);
            complete = run.Finished;
        }
        if ((pitch.HasValue || roll.HasValue) && rotationDriver.Ready)
        {
            var origin = space.CurrentCalibration().Origin;
            var current = PlaySpace.HeadAngles(space.StandingPose(head.Matrix));
            var frame = Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                origin.XX, origin.YX, origin.ZX, 0, origin.XY, origin.YY, origin.ZY, 0,
                origin.XZ, origin.YZ, origin.ZZ, 0, 0, 0, 0, 1));
            rotationDriver.SetReplayOrientation(Quaternion.Normalize(frame *
                Quaternion.CreateFromYawPitchRoll(yaw ?? current.Y, pitch ?? current.X, roll ?? current.Z)));
            space.JumpToRecordedPoint(point, raw.Position, run.HasHeight(index));
        }
        else if (pitch.HasValue || roll.HasValue)
            space.JumpToRecordedOrientation(point, pitch, yaw, roll, raw, run.HasHeight(index), head.Matrix);
        else if (yaw is float heading)
            space.JumpToRecordedPose(point, heading, raw, run.HasHeight(index));
        else
            space.JumpToRecordedPoint(point, raw.Position, run.HasHeight(index));
        if (complete)
        {
            customPlayback = null;
            ready = status = "Pattern finished. Hold Action to aim again.";
            return;
        }
        ready = status = $"Playing point {index}/{run.Count}. Press Action to stop.";
    }
}
