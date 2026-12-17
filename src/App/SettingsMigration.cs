// SettingsMigration: turns the text of an old settings.json (no SettingsVersion, key and mode names of before version 2) into the object with today's names.
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class SettingsMigration
{
    /// <summary>
    /// The settings file version of today's key and mode names. Version 1 is a file without the key.
    /// Going back is not supported: an app from before version 2 (V1.4.0-dev V29 and older) does not know the new names, and it reads RubberBandStrength and the pattern speed on their old scales.
    /// The way back is the copy "settings.json.old-..." that the first start makes.
    /// </summary>
    public const int CurrentVersion = 2;
    private const string VersionKey = "SettingsVersion";

    /// <summary>Version 1 keys and the keys that replaced them. RubberBandStrength / RubberBandPull are not here: the old RubberBandStrength is on another scale (see <see cref="ConvertRubberBand"/>).</summary>
    internal static readonly (string Old, string New)[] KeyRenames =
    [
        ("Drag", "SpaceDrag"), ("Turn", "SpaceTurn"),
        ("Gravity3D", "SpaceDrag3DGravity"), ("TurnDragSteps", "SpaceDrag3DDragSteps"), ("TurnStrength", "SpaceDrag3DAcceleration"),
        ("GlideResistance", "SpaceDrag3DResistance"), ("SpinResistance", "SpaceDrag3DTurnResistance"), ("ResistanceLocked", "SpaceDrag3DResistanceLocked"),
        ("FloorOffsetCm", "SpaceDrag3DFloorOffsetCm"), ("FloorOffsetAuto", "SpaceDrag3DFloorOffsetAuto"),
        ("FloorBounce", "SpaceDrag3DFloorBounce"), ("CeilingBounce", "SpaceDrag3DCeilingBounce"),
        ("FlySpeed", "FlightSpeed"), ("FlyTopSpeed", "FlightTopSpeed"), ("FlyAcceleration", "FlightAcceleration"),
        ("FlyRotationSmoothing", "FlightRotationSmoothing"), ("FlyBoostSpeed", "FlightBoostSpeed"),
        ("FlyPitchOffset", "FlightPitchOffset"), ("FlyYawOffset", "FlightYawOffset"), ("FlyDirection", "FlightDirection"),
        ("PlaySpaceCenterColor", "AccentColor1"),
        ("EditorDrag", "CustomPatternDrag"), ("EditorDrag3D", "CustomPatternDrag3D"), ("LockDragHeight", "CustomPatternLockHeight"),
        ("SaveHeight", "CustomPatternSaveHeight"), ("SaveRotation", "CustomPatternSaveRotation")
    ];

    /// <summary>Version 1 mode names (saved in Mode, in the wrist lists) and the names of the same modes today; the numbers did not change.</summary>
    internal static readonly (string Old, string New)[] ModeRenames = [("ControllerTurn", "SpaceDrag3D"), ("Fly", "Flight"), ("Normal", "Teleport")];

    private static readonly JsonDocumentOptions Tolerant = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>
    /// The file text as the object to deserialize, and whether it was an old file (then it is converted). Null for a file that holds JSON null.
    /// A file that is no JSON object, or broken, throws a <see cref="JsonException"/>. A file with a SettingsVersion is never converted, whatever the number.
    /// </summary>
    public static (JsonObject? Root, bool WasOld) Read(string text)
    {
        using var document = JsonDocument.Parse(text, Tolerant);
        if (document.RootElement.ValueKind == JsonValueKind.Null) return (null, false);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("settings.json does not hold a JSON object.");
        var values = new Dictionary<string, JsonElement>();
        var nodes = new Dictionary<string, JsonNode?>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            values[property.Name] = property.Value.Clone(); // a repeated key: the last one wins
            nodes[property.Name] = NodeOf(values[property.Name]);
        }
        bool wasOld = !values.ContainsKey(VersionKey);
        if (wasOld) ConvertVersion1(values, nodes);
        nodes[VersionKey] = JsonValue.Create(CurrentVersion);
        var root = new JsonObject();
        foreach (var (name, node) in nodes) root.Add(name, node);
        return (root, wasOld);
    }

    /// <summary>Reads from <paramref name="values"/> (the file as it was) and writes into <paramref name="nodes"/> (the result).</summary>
    private static void ConvertVersion1(Dictionary<string, JsonElement> values, Dictionary<string, JsonNode?> nodes)
    {
        ConvertRubberBand(values, nodes);
        foreach (var (old, current) in KeyRenames)
        {
            if (!values.ContainsKey(old)) continue;
            if (!values.ContainsKey(current)) nodes[current] = nodes[old]; // a file with both names: the new name wins
            nodes.Remove(old);
        }
        // A speed without the marker is on the old scale (new = old x 2 / 3; Load snaps it); the marker is gone for good.
        if (values.TryGetValue("PatternSpeedPercent", out var speed) && !values.ContainsKey("PatternSpeedRescaled") && speed.ValueKind == JsonValueKind.Number && speed.TryGetInt32(out int percent))
            nodes["PatternSpeedPercent"] = JsonValue.Create(percent * 2 / 3);
        nodes.Remove("PatternSpeedRescaled");
        if (values.TryGetValue("Mode", out var mode) && RenamedMode(mode, trim: true) is { } renamedMode) nodes["Mode"] = JsonValue.Create(renamedMode);
        RenameModesIn("WristMenuSlots", values, nodes);
        RenameModesIn("WristMenuOrder", values, nodes);
        RenameModesIn("WristMenuHiddenModes", values, nodes, trim: true);
    }

    /// <summary>
    /// In a version 1 file "RubberBandPull" is the current strength and "RubberBandStrength" is on the first scale: the pull becomes RubberBandStrength,
    /// a file with only the old strength gets it converted (null counts as missing).
    /// </summary>
    private static void ConvertRubberBand(Dictionary<string, JsonElement> values, Dictionary<string, JsonNode?> nodes)
    {
        nodes.Remove("RubberBandPull");
        nodes.Remove("RubberBandStrength");
        if (values.TryGetValue("RubberBandPull", out var pull) && pull.ValueKind != JsonValueKind.Null) nodes["RubberBandStrength"] = NodeOf(pull);
        else if (values.TryGetValue("RubberBandStrength", out var old) && old.ValueKind != JsonValueKind.Null)
            nodes["RubberBandStrength"] = old.ValueKind == JsonValueKind.Number && old.TryGetInt32(out int percent) ? JsonValue.Create(AppSettings.ConvertOldRubberBandStrength(percent)) : NodeOf(old);
    }

    /// <summary>The element as a node, as written in the file: a number keeps its text, a nested object keeps a repeated key (the reader takes the last one); null gives null.</summary>
    private static JsonNode? NodeOf(JsonElement element) =>
        element.ValueKind is JsonValueKind.Object or JsonValueKind.Array ? JsonNode.Parse(element.GetRawText(), null, Tolerant) : JsonValue.Create(element);

    /// <summary>The new name of a version 1 mode name (case does not matter, as when the file is read); null for anything else, also "pattern:" and "toggle:" keys. <paramref name="trim"/>: spaces around the name do not matter either (Mode and the hidden modes are read that way).</summary>
    private static string? RenamedMode(JsonElement item, bool trim)
    {
        if (item.ValueKind != JsonValueKind.String) return null;
        string name = trim ? item.GetString()!.Trim() : item.GetString()!;
        foreach (var (old, current) in ModeRenames)
            if (string.Equals(old, name, StringComparison.OrdinalIgnoreCase)) return current;
        return null;
    }

    private static void RenameModesIn(string key, Dictionary<string, JsonElement> values, Dictionary<string, JsonNode?> nodes, bool trim = false)
    {
        if (!values.TryGetValue(key, out var list) || list.ValueKind != JsonValueKind.Array) return;
        var items = new JsonArray();
        foreach (var item in list.EnumerateArray()) items.Add(RenamedMode(item, trim) is { } renamed ? JsonValue.Create(renamed) : NodeOf(item));
        nodes[key] = items;
    }
}
