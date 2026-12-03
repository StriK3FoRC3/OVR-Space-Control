// OpenVR input actions: controller controls, action sets, binding labels.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{

    /// <summary>The left stick as <see cref="ReadControls"/> last read it with the turn set active (zero otherwise or when the user has no binding for it).</summary>
    public Vector2 WalkStick { get; private set; }

    /// <summary>Both sticks of the turn set were delivered (active) in the last <see cref="ReadControls"/>; an undelivered stick reads 0 without being centered.</summary>
    public bool SticksDelivered { get; private set; }

    /// <summary>
    /// Reads the controls. <paramref name="turn"/> adds the turn set (both sticks). <paramref name="capture"/> runs that set at overlay-global priority so the game gets
    /// neither stick; without it the set runs at normal priority and the game still gets them (the wall walk with "Lock sticks" off).
    /// </summary>
    public (DigitalAction Teleport, DigitalAction Reset, float Stick, bool StickBound) ReadControls(bool turn = false, bool capture = true)
    {
        UpdateActionSets(turn, capture);
        AnalogAction axis = default, walk = default;
        DigitalAction action = default;
        if (turn)
        {
            Check(((delegate* unmanaged<ulong, AnalogAction*, uint, ulong, int>)Slot(input, 6))
                (turnAction, &axis, (uint)sizeof(AnalogAction), 0), "Read right stick");
            // The left stick of the same set (Spiderman mode's wall walk): captured together with the right one, so the game gets neither.
            Check(((delegate* unmanaged<ulong, AnalogAction*, uint, ulong, int>)Slot(input, 6))
                (walkAction, &walk, (uint)sizeof(AnalogAction), 0), "Read left stick");
            action = ReadDigitalAction(turnTeleportAction, "Read Space Turn teleport button");
        }
        if (action.Active == 0) action = ReadDigitalAction(teleportAction, "Read teleport button");
        WalkStick = walk.Active != 0 ? new Vector2(walk.X, walk.Y) : default;
        SticksDelivered = turn && axis.Active != 0 && walk.Active != 0;
        return (action, ReadDigitalAction(resetAction, "Read reset button"), axis.X, axis.Active != 0);
    }


    /// <summary>Flight boost button; read after <see cref="ReadControls"/> so the action set is current.</summary>
    public bool BoostHeld() => ReadDigitalAction(boostAction, "Read flight boost button").Held;

    public void ReleaseTurn()
    {
        if (turnSetActive) UpdateActionSets(false, turnSetCapture);
    }

    /// <summary>
    /// Switches the captured turn set off for this tick; the next <see cref="ReadControls"/> turns it on again at the other overlay-global priority,
    /// so SteamVR sees a changed set list and applies the block again. Does nothing unless the set is active with capture on.
    /// </summary>
    public void ReassertTurnSet()
    {
        if (!turnSetActive || !turnSetCapture) return;
        turnCapturePriority = turnCapturePriority == OverlayGlobalPriority ? OverlayGlobalPriority + 1 : OverlayGlobalPriority;
        UpdateActionSets(false, true);
    }

    private const int OverlayGlobalPriority = 0x01000000; // Valve's minimum overlay-global input priority.
    private int turnCapturePriority = OverlayGlobalPriority;

    private void UpdateActionSets(bool turn, bool capture)
    {
        ActionSet* sets = stackalloc ActionSet[4];
        uint count = 0;
        ulong pointerHand = WristPointer switch { WristMenuHand.Left => leftHandSource, WristMenuHand.Right => rightHandSource, _ => 0 };
        // Moving the wrist menu happens with the SteamVR dashboard open, where normal-priority sets get no input.
        // While armed, read Action at overlay-global priority for the pointing hand only.
        sets[count++] = WristGrabArmed && pointerHand != 0
            ? actionSet with { Priority = OverlayGlobalPriority, RestrictedToDevice = pointerHand }
            : actionSet;
        if (turn) sets[count++] = capture ? turnSet with { Priority = turnCapturePriority } : turnSet with { Priority = 0 };
        // The wrist sets also run at overlay-global priority, restricted to the pointing hand and only while needed,
        // so they take that hand's trigger/grip from the game (and from Action) only while it's using the wrist menu.
        if (pointerHand != 0)
        {
            if (WristClickArmed) sets[count++] = wristClickSet with { RestrictedToDevice = pointerHand };
            if (WristGrabArmed) sets[count++] = wristGrabSet with { RestrictedToDevice = pointerHand };
        }
        Check(((delegate* unmanaged<ActionSet*, uint, uint, int>)Slot(input, 4))
            (sets, (uint)sizeof(ActionSet), count), "Read controller actions");
        turnSetActive = turn;
        turnSetCapture = capture;
    }


    public bool RefreshBindingLabels(long now)
    {
        if (now < nextBindingLabelRead) return false;
        // No action-state update here: OpenVR's "changed" flag is relative to the previous update, so an extra one
        // between two ReadControls calls would swallow a press edge. The main loop and PumpInput already keep it current.
        nextBindingLabelRead = now + 1000;
        var labels = new ControllerBindingLabels(
            BindingLabel(actionSet.Handle, teleportAction), BindingLabel(actionSet.Handle, resetAction), BindingLabel(actionSet.Handle, boostAction));
        if (BindingLabels == labels) return false;
        if (DebugLog.Enabled)
            DebugLog.Write("Bindings", $"Labels: action={labels.Action ?? "unavailable"}, reset={labels.Reset ?? "unavailable"}, boost={labels.Boost ?? "unavailable"}");
        BindingLabels = labels;
        return true;
    }

    private string? BindingLabel(ulong set, ulong action)
    {
        const uint maxOrigins = 16;
        ulong* origins = stackalloc ulong[(int)maxOrigins];
        new Span<ulong>(origins, (int)maxOrigins).Clear();
        int result = ((delegate* unmanaged<ulong, ulong, ulong*, uint, int>)Slot(input, 24))
            (set, action, origins, maxOrigins);
        if (result != 0) return BindingPathLabel(action);

        const int bufferSize = 256;
        const int handAndInputSource = 1 | 4;
        byte* buffer = stackalloc byte[bufferSize];
        var names = new List<string>();
        for (int i = 0; i < maxOrigins && origins[i] != 0; i++)
        {
            result = ((delegate* unmanaged<ulong, byte*, uint, int, int>)Slot(input, 25))
                (origins[i], buffer, bufferSize, handAndInputSource);
            if (result != 0) continue;
            var bytes = new ReadOnlySpan<byte>(buffer, bufferSize);
            int end = bytes.IndexOf((byte)0);
            if (end <= 0) continue;
            string name = string.Join(" ", System.Text.Encoding.UTF8.GetString(bytes[..end])
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length != 0 && !names.Contains(name)) names.Add(name);
        }
        return names.Count == 0 ? BindingPathLabel(action) : string.Join(" / ", names);
    }

    // SteamVR can provide binding paths before it provides localized origin labels.
    private string? BindingPathLabel(ulong action)
    {
        const uint capacity = 16;
        InputBindingInfo* bindings = stackalloc InputBindingInfo[(int)capacity];
        uint count = 0;
        int result = ((delegate* unmanaged<ulong, InputBindingInfo*, uint, uint, uint*, int>)Slot(input, 27))
            (action, bindings, (uint)sizeof(InputBindingInfo), capacity, &count);
        if (result != 0) return null;

        var names = new List<string>();
        for (int i = 0; i < Math.Min(count, capacity); i++)
        {
            string device = ReadBindingString(bindings[i].Device);
            string input = ReadBindingString(bindings[i].Input);
            string slot = ReadBindingString(bindings[i].InputSlot);
            int lastSlash = input.LastIndexOf('/');
            string control = input[(lastSlash + 1)..].Replace('_', ' ');
            if (control.Length == 0) continue;
            string hand = device.EndsWith("/left", StringComparison.Ordinal) ? "Left " :
                device.EndsWith("/right", StringComparison.Ordinal) ? "Right " : "";
            string suffix = slot is "click" or "touch" ? " " + slot : "";
            string name = hand + char.ToUpperInvariant(control[0]) + control[1..] + suffix;
            if (!names.Contains(name)) names.Add(name);
        }
        return names.Count == 0 ? null : string.Join(" / ", names);
    }

    private static string ReadBindingString(byte* value)
    {
        var bytes = new ReadOnlySpan<byte>(value, 128);
        int end = bytes.IndexOf((byte)0);
        return end < 0 ? "" : System.Text.Encoding.UTF8.GetString(bytes[..end]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputBindingInfo
    {
        public fixed byte Device[128];
        public fixed byte Input[128];
        public fixed byte Mode[128];
        public fixed byte InputSlot[128];
        public fixed byte SourceType[32];
    }

    private DigitalAction ReadDigitalAction(ulong handle, string operation)
    {
        DigitalAction action = default;
        Check(((delegate* unmanaged<ulong, DigitalAction*, uint, ulong, int>)Slot(input, 5))
            (handle, &action, (uint)sizeof(DigitalAction), 0), operation);
        return action;
    }
}
