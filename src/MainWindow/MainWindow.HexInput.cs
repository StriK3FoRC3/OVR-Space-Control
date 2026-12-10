// Main window: typing a hex code into the Accent color page's chips (desktop keys, Ctrl+V, SteamVR keyboard) and SetPickedColor.
using System.Runtime.InteropServices;

internal sealed partial class MainWindow
{
    /// <summary>Typing into the hex chip of the picked colour. <see cref="hexText"/>: the digits so far (0-9 A-F, at most 6). <see cref="hexKeyboard"/>: the SteamVR keyboard is open for it (desktop keys do nothing then).</summary>
    private bool hexTyping, hexKeyboard;
    private string hexText = "";

    private const string HexNeedsDigits = "A hex color needs 3 or 6 digits (0-9, A-F).";
    private const string HexNotAColor = "That is not a hex color. Use 6 digits like FF4689.";
    private const string HexKeyboardFailed = "SteamVR keyboard could not open. Select the hex color to retry.";

    /// <summary>The last hex message (shown in the dashboard footer while the Accent color page is open, see <see cref="DashboardStatus"/>).</summary>
    private string? hexMessage;

    private int PickedColor => accentColorPick2 ? accentColor2 : playSpaceCenterColor;

    /// <summary>Sets the colour the picker edits (Color 1 or Color 2): used by the sliders and the hex chips alike.</summary>
    private void SetPickedColor(int rgb)
    {
        rgb &= 0xFFFFFF;
        if (rgb == PickedColor) return;
        if (accentColorPick2) accentColor2 = rgb;
        else playSpaceCenterColor = rgb;
        if (settingsFile is not null) saveSettingsAt = AppClock.Ms + 250;
    }

    /// <summary>Selecting a hex chip: picks that colour for editing and starts typing its code (empty, the chip shows the current code).</summary>
    private void BeginHexTyping(bool second)
    {
        accentColorPick2 = second;
        hexMessage = null;
        (hexTyping, hexKeyboard, hexText) = (true, false, "");
    }

    private void ShowHexMessage(string message) => ready = status = hexMessage = message;

    /// <summary>The footer text while the SteamVR dashboard is open: wrist text first, then a hex message of the open Accent color page, then the mode text.</summary>
    private string DashboardStatus() => wristStatus ?? (settingsOpen && centerColorPickerOpen ? hexMessage : null) ??
        (mode == TeleportMode.Custom ? ready : !teleportEnabled ? PausedStatus() : "Close the SteamVR dashboard to use Action.");

    /// <summary>Ends typing. With <paramref name="apply"/> a text of 3 or 6 digits becomes the picked colour; any other text is dropped.</summary>
    private void EndHexTyping(bool apply)
    {
        if (!hexTyping) return;
        string text = hexText;
        (hexTyping, hexKeyboard, hexText) = (false, false, "");
        if (apply && text.Length is 3 or 6 && HexColor.TryParse(text, out int rgb)) SetPickedColor(rgb);
    }

    /// <summary>The Accent color page is closed or left while typing: no typing state may stay behind.</summary>
    private void DropStaleHexTyping()
    {
        if (!(settingsOpen && centerColorPickerOpen)) hexMessage = null;
        if (hexTyping && !(settingsOpen && centerColorPickerOpen)) EndHexTyping(false);
        if (hexKeyboard && (vr is null || !vr.NameKeyboardOpen)) EndHexTyping(false);
    }

    /// <summary>One desktop key while typing: digits add (at most 6), Backspace removes, Enter applies, Escape cancels, Ctrl+V pastes. Everything else is ignored.</summary>
    private void HexKey(char key)
    {
        if (!hexTyping || hexKeyboard) return;
        switch (key)
        {
            case '\r':
                if (hexText.Length is 0 or 3 or 6) EndHexTyping(true);
                else
                {
                    EndHexTyping(false);
                    ShowHexMessage(HexNeedsDigits);
                }
                break;
            case '\u001b': EndHexTyping(false); break;
            case '\b':
                if (hexText.Length > 0) hexText = hexText[..^1];
                break;
            case '\u0016': HexPaste(ReadClipboardText()); break;
            default:
                if (char.IsAsciiHexDigit(key) && hexText.Length < 6) hexText += char.ToUpperInvariant(key);
                break;
        }
    }

    /// <summary>Pasted text that is a hex color becomes the 6 digits; anything else is ignored.</summary>
    private void HexPaste(string? text)
    {
        if (hexTyping && !hexKeyboard && HexColor.TryParse(text, out int rgb)) hexText = HexColor.Format(rgb)[1..];
    }

    private static string? ReadClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (Exception exception) when (exception is ExternalException or System.Threading.ThreadStateException)
        {
            return null; // another program holds the clipboard
        }
    }

    /// <summary>Opens the SteamVR keyboard with the current 6 digits; if it does not open, typing ends with a status.</summary>
    private void OpenHexKeyboard()
    {
        if (!hexTyping || vr is null) return;
        if (vr.ShowNameKeyboard(HexColor.Format(PickedColor)[1..], "Hex color (6 digits, like FF4689)", 7) != 0)
        {
            EndHexTyping(false);
            ShowHexMessage(HexKeyboardFailed);
            RefreshPanel();
            return;
        }
        hexKeyboard = true;
    }

    /// <summary>The SteamVR keyboard closed: text given is applied if it is a hex color (else a status, no change); no text just ends typing.</summary>
    private void FinishHexKeyboard(string? text)
    {
        if (!hexTyping) return;
        EndHexTyping(false);
        if (text is null) return;
        if (HexColor.TryParse(text, out int rgb)) SetPickedColor(rgb);
        else ShowHexMessage(HexNotAColor);
    }
}
