// WristMenu lit rule: the one predicate for a lit (selected) button (DrawButton and LitKeys share it) and the entry keys of the buttons drawn lit (what the pattern reroll follows).

internal static partial class WristMenu
{
    /// <summary>The one rule for a lit (selected) button: its mode or pattern is the active one (<paramref name="modeSelected"/>) or its toggle is on, and it is not unavailable. The drawing (DrawButton) and <see cref="LitKeys"/> both use it.</summary>
    public static bool IsLit(WristEntry entry, bool modeSelected, WristToggleState toggles)
    {
        bool toggleOn = entry.Toggle is WristToggle toggle && toggles.IsOn(toggle);
        bool unavailable = entry.Toggle is WristToggle unavailableToggle && toggles.IsUnavailable(unavailableToggle);
        return (modeSelected || toggleOn) && !unavailable;
    }

    /// <summary>The entry keys of every button the panel draws lit for this state (what <see cref="LitPattern"/> patterns belong to).</summary>
    public static List<string> LitKeys(TeleportMode? active, WristLayout layout, string? activePattern, WristToggleState toggles)
    {
        var keys = new List<string>();
        int selectedSlot = SelectedSlot(active, layout, activePattern);
        foreach (int i in layout.Items)
            if (IsLit(layout.Entries[i], i == selectedSlot, toggles)) keys.Add(layout.Entries[i].Key);
        return keys;
    }
}
