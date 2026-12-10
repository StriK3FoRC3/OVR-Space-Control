// SavedPattern, PatternLibrary, CustomPlayback, CustomEditorState.
using System.Numerics;
using System.Text.Json;

internal readonly record struct CustomEditorState(bool Recording, bool Drag, bool LockHeight, int PointCount,
    int IntervalMs, string? Name = null, bool Naming = false, bool ConfirmDelete = false, int Page = 0,
    string[]? Names = null, int Selected = -1, bool Repeat = true, bool RandomOrder = false, bool SaveRotation = true, string? HeadsetPose = null, bool SaveHeight = true, SavedPattern? Pattern = null, int EditScroll = -1, bool Drag3D = false);

internal sealed record SavedPattern(Vector3[] Points, int IntervalMs, string? Name = null, float[]? Yaws = null)
{
    public const int DefaultIntervalMs = 500;

    private readonly bool? useRecordedHeight;
    public bool UseRecordedHeight
    {
        get => useRecordedHeight ?? Yaws is not null;
        init => useRecordedHeight = value;
    }
    public bool SmoothTransition { get; init; }
    public int[]? TravelTimesMs { get; init; }
    public int TravelTimeAt(int index) => EditedValues is { } edited && index < edited.Length && edited[index] is { Length: 7 } row
        ? Math.Clamp((int)(row[6] ?? IntervalMs), 10, 60000) : TravelTimesMs is { } times && index < times.Length
        ? Math.Clamp(times[index], 10, 60000) : Math.Clamp(IntervalMs, 10, 60000);

    /// <summary>The stored travel time of a point (edited Time cell or saved travel time), or null when it was never set and follows the interval.</summary>
    public float? RawTravelTime(int index) => EditedValues is { } edited && index < edited.Length && edited[index] is { Length: 7 } row
        ? row[6] : TravelTimesMs is { } times && index < times.Length ? times[index] : null;

    // Nullable overrides preserve the distinction between zero and an ignored field.
    public float?[][]? EditedValues { get; init; }

    public float? CellValue(int point, int field)
    {
        if (EditedValues is { } edited && point < edited.Length && edited[point] is { Length: 7 } values)
            return field == 6 ? TravelTimeAt(point) : values[field];
        return field switch
        {
            0 => Points[point].X,
            1 => UseRecordedHeight ? Points[point].Y : null,
            2 => Points[point].Z,
            3 => Yaws is { } yaws ? yaws[point] * 180 / MathF.PI : null,
            6 => TravelTimeAt(point),
            _ => null
        };
    }

    public string CellText(int point, int field) => CellValue(point, field)?.ToString(field is >= 0 and <= 5 ? "0.###" : "0.######") ?? "-";

    public SavedPattern AppendPoint()
    {
        var rows = Enumerable.Range(0, Points.Length)
            .Select(index => Enumerable.Range(0, 7).Select(field => field == 6 ? RawTravelTime(index) : CellValue(index, field)).ToArray()).ToList();
        var last = Points[^1];
        rows.Add([last.X, null, last.Z, null, null, null, null]);
        return this with { Points = [.. Points, last with { Y = 0 }], Yaws = null,
            UseRecordedHeight = false, EditedValues = rows.ToArray() };
    }

    /// <summary>
    /// Patterns saved by an older version have every edited row's Time frozen to one value (the interval of that moment: editing or adding a point copied it into the rows),
    /// which would make the Interval stepper do nothing. Files without <see cref="TimesVersion"/> (written before the fix) whose stored times are all the same
    /// and that have no saved travel times are the frozen signature: the times are cleared so they follow the interval again.
    /// Files the new version saved carry the marker and are never changed.
    /// </summary>
    public SavedPattern WithoutFrozenTimes()
    {
        if (TimesVersion >= CurrentTimesVersion || TravelTimesMs is not null || EditedValues is not { } rows) return this;
        float? frozen = null;
        bool any = false;
        foreach (var row in rows)
        {
            if (row is not { Length: 7 }) return this;
            if (row[6] is not float time) continue;
            if (frozen is { } first && first != time) return this;
            frozen = time;
            any = true;
        }
        if (!any) return this;
        return this with { EditedValues = rows.Select(row => { var copy = (float?[])row.Clone(); copy[6] = null; return copy; }).ToArray() };
    }

    public bool Repeat { get; init; } = true;
    public bool RandomOrder { get; init; }

    /// <summary>Format marker: 2 = saved by a version without the frozen-Time bug (see <see cref="WithoutFrozenTimes"/>); 0 = an older file.</summary>
    public const int CurrentTimesVersion = 2;
    public int TimesVersion { get; init; }
}

internal sealed class PatternLibrary(string legacyPath)
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };
    private readonly string folder = Path.ChangeExtension(legacyPath, null);
    private readonly Dictionary<int, string> files = [];
    private readonly Dictionary<int, string?> names = [];

    /// <summary>How many times <see cref="Read"/> scanned the folder (a self-test checks that a plain Save does not).</summary>
    internal int ReadCount { get; private set; }

    public static PatternLibrary ForAppFolder() => new(Path.Combine(AppContext.BaseDirectory, "custom-patterns.json"));

    public Dictionary<int, SavedPattern> Read()
    {
        ReadCount++;
        Migrate();
        var patterns = new Dictionary<int, SavedPattern>();
        if (!Directory.Exists(folder)) return patterns;
        foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            SavedPattern? pattern;
            try { pattern = JsonSerializer.Deserialize<SavedPattern>(File.ReadAllText(file), Json); }
            catch (JsonException) { Forget(file); continue; }
            catch (FileNotFoundException) { Forget(file); continue; }
            // A locked or unreadable file is skipped, never deleted or overwritten: its slot is forgotten so a new recording cannot get it.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Forget(file); continue; }
            if (pattern is null || !IsValid(pattern)) { Forget(file); continue; }

            int slot = files.FirstOrDefault(pair => PathsEqual(pair.Value, file)).Key;
            if (slot == 0)
            {
                slot = files.Count == 0 ? 1 : files.Keys.Max() + 1;
                files.Add(slot, file);
            }
            var named = string.IsNullOrWhiteSpace(pattern.Name)
                ? pattern with { Name = Path.GetFileNameWithoutExtension(file) } : pattern;
            named = named.WithoutFrozenTimes();
            names[slot] = named.Name;
            patterns.Add(slot, named);
        }
        return patterns;
    }

    private void Forget(string file)
    {
        int slot = files.FirstOrDefault(pair => PathsEqual(pair.Value, file)).Key;
        if (slot == 0) return;
        files.Remove(slot);
        names.Remove(slot);
    }

    /// <summary>Stable id of a pattern (its file name, which only changes when it is renamed); valid after <see cref="Read"/>.</summary>
    public string? KeyOf(int slot) => files.TryGetValue(slot, out string? file) ? Path.GetFileName(file) : null;

    public SavedPattern? Load(int slot)
    {
        if (!Read().TryGetValue(slot, out SavedPattern? pattern)) return null;
        return pattern with { IntervalMs = Math.Clamp(pattern.IntervalMs, 10, 60000) };
    }

    /// <summary>The largest coordinate (metres) of a point a file may hold; Read skips a file past it, so recording refuses such a point too.</summary>
    public const float MaxCoordinate = 100000;

    public static bool InRange(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) &&
        MathF.Abs(p.X) <= MaxCoordinate && MathF.Abs(p.Y) <= MaxCoordinate && MathF.Abs(p.Z) <= MaxCoordinate;

    private static bool IsValid(SavedPattern pattern) =>
        pattern.Points is { Length: > 0 and <= 256 } &&
        pattern.Points.All(InRange) &&
        (pattern.Yaws is not { } yaws || (yaws.Length == pattern.Points.Length && yaws.All(float.IsFinite))) &&
        (pattern.EditedValues is not { } rows || (rows.Length == pattern.Points.Length && rows.All(row =>
            row is { Length: 7 } && row.All(value => value is not float number || (float.IsFinite(number) && MathF.Abs(number) <= 100000)))));

    public void Save(int slot, SavedPattern pattern)
    {
        // A slot whose file is already known (and still there) needs no scan of the whole folder.
        string? oldFile, oldName = null;
        bool known = files.TryGetValue(slot, out oldFile) && names.TryGetValue(slot, out oldName) && File.Exists(oldFile);
        bool onDisk = known;
        if (!known)
        {
            var existing = Read();
            files.TryGetValue(slot, out oldFile);
            onDisk = existing.TryGetValue(slot, out var old);
            oldName = old?.Name;
        }
        Directory.CreateDirectory(folder);
        string destination = onDisk && oldFile is not null && oldName == pattern.Name
            ? oldFile : AvailableFile(FileStem(pattern.Name, slot), oldFile);
        Write(destination, JsonSerializer.Serialize(pattern with { TimesVersion = SavedPattern.CurrentTimesVersion }, Json), overwrite: oldFile is not null && PathsEqual(oldFile, destination));
        if (oldFile is not null && !PathsEqual(oldFile, destination))
        {
            try { File.Delete(oldFile); }
            catch
            {
                File.Delete(destination);
                throw;
            }
        }
        files[slot] = destination;
        names[slot] = string.IsNullOrWhiteSpace(pattern.Name) ? Path.GetFileNameWithoutExtension(destination) : pattern.Name;
    }

    public void Delete(int slot)
    {
        Read();
        if (!files.TryGetValue(slot, out string? file)) return;
        File.Delete(file);
        files.Remove(slot);
        names.Remove(slot);
    }

    private void Migrate()
    {
        if (!File.Exists(legacyPath)) return;
        Dictionary<int, SavedPattern> legacy;
        try { legacy = JsonSerializer.Deserialize<Dictionary<int, SavedPattern>>(File.ReadAllText(legacyPath), Json) ?? []; }
        catch (JsonException)
        {
            // A corrupt legacy file is renamed (never deleted) so the folder patterns still load.
            try { File.Move(legacyPath, legacyPath + ".corrupt." + Guid.NewGuid().ToString("N")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked legacy file: the folder patterns still load and the migration runs again on the next Read.
            return;
        }
        legacy = legacy.Where(pair => pair.Value is not null).ToDictionary();
        Directory.CreateDirectory(folder);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (slot, pattern) in legacy.OrderBy(pair => pair.Key))
        {
            string contents = JsonSerializer.Serialize(pattern, Json);
            string stem = FileStem(pattern.Name, slot);
            for (int suffix = 1; ; suffix++)
            {
                string file = Candidate(stem, suffix);
                if (claimed.Contains(file)) continue;
                if (File.Exists(file))
                {
                    if (File.ReadAllText(file) != contents) continue;
                }
                else Write(file, contents, overwrite: false);
                claimed.Add(file);
                break;
            }
        }
        string backup = legacyPath + ".migrated";
        if (File.Exists(backup)) backup += "." + Guid.NewGuid().ToString("N");
        File.Move(legacyPath, backup);
    }

    private static string FileStem(string? name, int slot)
    {
        if (string.IsNullOrWhiteSpace(name)) return $"Pattern {slot}";
        var invalid = Path.GetInvalidFileNameChars();
        string stem = new string(name.Select(c => invalid.Contains(c) ? '_' : c).Take(100).ToArray()).Trim().TrimEnd('.');
        if (stem.Length == 0) return $"Pattern {slot}";
        string device = stem.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" ||
            (device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) && char.IsDigit(device[3])))
            stem = "_" + stem;
        return stem;
    }

    private string Candidate(string stem, int suffix) =>
        Path.Combine(folder, suffix == 1 ? $"{stem}.json" : $"{stem} ({suffix}).json");

    private string AvailableFile(string stem, string? current)
    {
        for (int suffix = 1; ; suffix++)
        {
            string candidate = Candidate(stem, suffix);
            if (current is not null && PathsEqual(candidate, current)) return current;
            if (!File.Exists(candidate)) return candidate;
        }
    }

    private static bool PathsEqual(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private static void Write(string file, string contents, bool overwrite)
    {
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            // Flushed to disk before the rename (like SettingsFile.Save), so a crash cannot leave an empty pattern file.
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(contents);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, file, overwrite);
        }
        finally { File.Delete(temporary); }
    }

}

internal sealed class CustomPlayback
{
    private readonly SavedPattern pattern;
    private readonly int[] order;

    public Vector3 ResolvePoint(Vector3 point, int index, Vector3 current)
    {
        int i = index - 1;
        if (pattern.CellValue(i, 0) is null) point.X = current.X;
        if (pattern.CellValue(i, 1) is null) point.Y = current.Y;
        if (pattern.CellValue(i, 2) is null) point.Z = current.Z;
        return point;
    }

    public CustomPlayback(SavedPattern pattern, Vector3? start = null)
    {
        if (start is Vector3 destination)
        {
            Vector3 offset = destination - pattern.Points[0];
            offset.Y = 0;
            pattern = pattern with { Points = pattern.Points.Select(point => point + offset).ToArray() };
        }
        this.pattern = pattern;
        order = Enumerable.Range(0, pattern.Points.Length).ToArray();
        if (pattern.RandomOrder)
        {
            FloorPattern.Shuffle(order);
            if (start.HasValue) (order[0], order[Array.IndexOf(order, 0)]) = (0, order[0]);
        }
    }

    private int next;
    private long? deadline;
    public bool Finished => next == order.Length;
    public bool Due(long now) => !Finished && (deadline is null || now >= deadline);

    public (Vector3 Point, int Index) TakePoint(long now)
    {
        int index = order[next++];
        if (Finished && pattern.Repeat)
        {
            next = 0;
            if (pattern.RandomOrder) FloorPattern.Shuffle(order, index);
        }
        // A point's Time is the wait before jumping to it (like smooth travel time), so wait the Time of the point coming next.
        int wait = pattern.TravelTimeAt(Finished ? index : order[next]);
        long scheduled = (deadline ?? now) + wait;
        deadline = scheduled > now ? scheduled : now + wait;
        return (pattern.Points[index], index + 1);
    }

    private (Vector3 From, Vector3 To, Vector3 FromAngles, Vector3 ToAngles, int Index, long Start, int Duration)? segment;
    public Matrix34? TransitionHead { get; private set; }
    public bool SmoothTransition => pattern.SmoothTransition;

    private void StartSegment(long now, Vector3 from, Vector3 angles)
    {
        var (point, index) = TakePoint(now);
        var to = new Vector3(AngleAt(index, 4) ?? angles.X, YawAt(index) ?? angles.Y, AngleAt(index, 5) ?? angles.Z);
        segment = (from, ResolvePoint(point, index, from), angles, to, index, now, pattern.TravelTimeAt(index - 1));
    }

    public (Vector3 Point, Vector3 Angles, int Index, bool Complete) Sample(long now, Matrix34 standing, Matrix34 raw)
    {
        if (segment is null)
        {
            TransitionHead = raw;
            StartSegment(now, standing.Position, PlaySpace.HeadAngles(standing));
            var first = segment!.Value;
            bool finished = Finished;
            if (!finished)
                StartSegment(now, first.To, first.ToAngles);
            return (first.To, first.ToAngles, first.Index, finished);
        }
        var travel = segment!.Value;
        float progress = Math.Clamp((now - travel.Start) / (float)travel.Duration, 0, 1);
        var delta = travel.ToAngles - travel.FromAngles;
        var angles = travel.FromAngles + progress * new Vector3(MathF.IEEERemainder(delta.X, MathF.Tau),
            MathF.IEEERemainder(delta.Y, MathF.Tau), MathF.IEEERemainder(delta.Z, MathF.Tau));
        if (YawAt(travel.Index).HasValue && AngleAt(travel.Index, 4).HasValue && AngleAt(travel.Index, 5).HasValue)
        {
            // Euler pitch folds past vertical. Interpolate the full rotations so a flip keeps turning.
            var from = travel.FromAngles;
            var to = travel.ToAngles;
            var rotation = Quaternion.Slerp(Quaternion.CreateFromYawPitchRoll(from.Y, from.X, from.Z),
                Quaternion.CreateFromYawPitchRoll(to.Y, to.X, to.Z), progress);
            angles = PlaySpace.HeadAngles(Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, rotation),
                Vector3.Transform(Vector3.UnitY, rotation), Vector3.Transform(Vector3.UnitZ, rotation), default));
        }
        bool complete = progress >= 1 && Finished;
        if (progress >= 1 && !complete)
            StartSegment(now, travel.To, angles);
        return (Vector3.Lerp(travel.From, travel.To, progress), angles, travel.Index, complete);
    }

    public int Count => pattern.Points.Length;
    public float? AngleAt(int index, int field) => pattern.CellValue(index - 1, field) is float degrees
        ? degrees * MathF.PI / 180 : null;
    public float? YawAt(int index) => AngleAt(index, 3);
    public bool HasHeight(int index) => pattern.CellValue(index - 1, 1).HasValue;
}
