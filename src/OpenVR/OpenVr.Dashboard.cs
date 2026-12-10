// OpenVR dashboard overlay, name keyboard, dashboard pointer and quit event.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{
    public bool QuitRequested()
    {
        // The Windows VREvent_t has a 16-byte header and a 48-byte data union.
        uint* data = stackalloc uint[16];
        while (((delegate* unmanaged<uint*, uint, byte>)Slot(system, 30))(data, 64) != 0)
        {
            if (data[0] == 700) return true;
            // VREvent_SceneApplicationChanged (404) / InputFocusChanged (406) / SceneApplicationStateChanged (412) / DashboardDeactivated (503)
            // (numbers from NativeDriver/vendor/openvr/openvr_driver.h): the game may have the input focus again.
            if (data[0] is 404 or 406 or 412 or 503) focusEvent = true;
            // VREvent_ChaperoneDataHasChanged (800), ChaperoneUniverseHasChanged (801), ChaperoneTempDataHasChanged (802), ChaperoneSettingsHaveChanged (803),
            // SeatedZeroPoseReset (804), ChaperoneFlushCache (805), ChaperoneRoomSetupStarting (806), ChaperoneRoomSetupCommitted (807, the old ChaperoneRoomSetupFinished),
            // StandingZeroPoseReset (808): the calibration read from SteamVR may be old now.
            if (data[0] is >= 800 and <= 808) chaperoneEvent = true;
        }
        return false;
    }

    private bool focusEvent, chaperoneEvent;

    /// <summary>True once when a chaperone or zero-pose event was seen since the last call (<see cref="QuitRequested"/> reads the events).</summary>
    public bool TakeChaperoneEvent()
    {
        bool seen = chaperoneEvent;
        chaperoneEvent = false;
        return seen;
    }

    /// <summary>True once when an input-focus or dashboard-closed event was seen since the last call (<see cref="QuitRequested"/> reads the events).</summary>
    public bool TakeFocusEvent()
    {
        bool seen = focusEvent;
        focusEvent = false;
        return seen;
    }

    public int Calibration => ((delegate* unmanaged<int>)Slot(chaperone, 0))();
    public bool DashboardVisible => ((delegate* unmanaged<byte>)Slot(overlay, 68))() != 0;
    public bool DashboardActive => dashboard != 0 &&
        ((delegate* unmanaged<ulong, byte>)Slot(overlay, 69))(dashboard) != 0;

    // The timing of the icon tries (the number of tries and the wait live in DashboardSetup).
    private readonly DashboardSetup dashboardSetup = new();

    /// <summary>Sets up the dashboard overlay. Safe to call again after it threw: the overlay is created only while there is none, the rest can be repeated. A failed icon never throws (see <see cref="RetryDashboardIcon"/>).</summary>
    public void CreateDashboard()
    {
        if (dashboard == 0)
            UseString(AppKey, key => UseString("OVR Space Control", name =>
            {
                ulong panel = 0, icon = 0;
                int error = ((delegate* unmanaged<byte*, byte*, ulong*, ulong*, int>)Slot(overlay, 67))
                    (key, name, &panel, &icon);
                if (error != 0)
                {
                    // An earlier call may have timed out here while SteamVR did create the overlay: look it up by its key (FindOverlay).
                    ulong found = 0;
                    if (((delegate* unmanaged<byte*, ulong*, int>)Slot(overlay, 0))(key, &found) != 0 || found == 0)
                        Check(error, "Create SteamVR dashboard");
                    (panel, icon) = (found, 0);
                }
                dashboard = panel;
                dashboardIcon = icon;
            }));
        Check(((delegate* unmanaged<ulong, int, int>)Slot(overlay, 50))(dashboard, 1), "Enable dashboard controller input");
        var scale = new Vector2(DashboardPanel.Width, DashboardPanel.Height);
        Check(((delegate* unmanaged<ulong, Vector2*, int>)Slot(overlay, 52))(dashboard, &scale), "Set dashboard input scale");
        // 1.6 m was the width of the 1024 px panel: the same metres per pixel keeps every element its size in VR.
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(dashboard, 1.6f * DashboardPanel.Width / 1024f), "Size dashboard");
        RetryDashboardIcon(AppClock.Ms);
        int adapter = -1;
        ((delegate* unmanaged<int*, void>)Slot(system, 8))(&adapter); // GetDXGIOutputInfo
        dashboardAdapter = adapter;
        previousDashboardPixels = null; // a new texture: the next picture is sent even when it equals the last one
        CreateDashboardTexture();
    }

    /// <summary>Tries the cosmetic dashboard icon when it is not set yet, at most every 3 s and 10 times in all (a try can block about 1 s). Never throws.</summary>
    public void RetryDashboardIcon(long nowMs)
    {
        if (dashboardIcon == 0 || !dashboardSetup.IconMayTry(nowMs)) return;
        int error = 0;
        try
        {
            UseString(Path.Combine(Assets, "dashboard-icon.png"), path =>
                error = ((delegate* unmanaged<ulong, byte*, int>)Slot(overlay, 63))(dashboardIcon, path));
        }
        catch (Exception exception)
        {
            error = -1;
            DebugLog.ErrorLimited("Dashboard icon could not be set", exception);
        }
        dashboardSetup.IconTried(error == 0, nowMs);
        if (error > 0) DebugLog.ErrorLimited("Dashboard icon could not be set", new InvalidOperationException($"Set dashboard icon failed (SteamVR error {error})."));
    }

    private int dashboardAdapter = -1;
    private long nextDashboardTextureTry;

    private void CreateDashboardTexture()
    {
        dashboardTexture?.Dispose(); // CreateDashboard can run again: no leaked texture pair
        dashboardTexture = DashboardTexture.TryCreate(dashboardAdapter);
        if (dashboardTexture is not null)
            ((delegate* unmanaged<ulong, int, int>)Slot(overlay, 28))(dashboard, 1); // Gamma color space
    }

    public void UploadDashboard(byte[] bgra)
    {
        if (previousDashboardPixels is not null && bgra.AsSpan().SequenceEqual(previousDashboardPixels)) return;
        if (!TrySubmitDashboardTexture(bgra))
        {
            DashboardPanel.SwapRedBlue(bgra);
            try
            {
                fixed (byte* pixels = bgra)
                    Check(((delegate* unmanaged<ulong, byte*, uint, uint, uint, int>)Slot(overlay, 62))
                        (dashboard, pixels, DashboardPanel.Width, DashboardPanel.Height, 4), "Draw SteamVR dashboard");
            }
            finally { DashboardPanel.SwapRedBlue(bgra); }
        }
        previousDashboardPixels ??= new byte[bgra.Length];
        bgra.CopyTo(previousDashboardPixels, 0);
    }

    private bool TrySubmitDashboardTexture(byte[] bgra)
    {
        if (dashboardTexture is null && dashboard != 0 && AppClock.Ms >= nextDashboardTextureTry)
        {
            // An earlier failure only switched to raw pixels for a while: try the shared texture again.
            nextDashboardTextureTry = AppClock.Ms + 5000;
            CreateDashboardTexture();
        }
        if (dashboardTexture is not { } texture) return false;
        var native = new OverlayTexture(texture.Upload(bgra), 0, 1); // DirectX, gamma-encoded BGRA
        if (native.Handle != 0 &&
            ((delegate* unmanaged<ulong, OverlayTexture*, int>)Slot(overlay, 60))(dashboard, &native) == 0)
            return true;
        Trace.WriteLine("SteamVR shared dashboard texture submission failed. Falling back to raw pixels.");
        texture.Dispose();
        dashboardTexture = null;
        nextDashboardTextureTry = AppClock.Ms + 5000; // Retry the shared texture later; this frame goes out as raw pixels.
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct OverlayTexture(nint Handle, int Type, int ColorSpace);

    private ulong nameKeyboardToken;
    public bool NameKeyboardOpen { get; private set; }

    /// <param name="maxLength">The most characters the keyboard accepts.</param>
    public int ShowNameKeyboard(string name, string title = "Pattern name", int maxLength = 32)
    {
        if (NameKeyboardOpen) return 0;
        int error = 0;
        ulong token = ++nameKeyboardToken;
        UseString(title, description => UseString(name, existing =>
        {
            const uint modal = 1 << 1;
            error = ((delegate* unmanaged<ulong, int, int, uint, byte*, uint, byte*, ulong, int>)Slot(overlay, 75))
                (dashboard, 0, 0, modal, description, (uint)maxLength, existing, token);
        }));
        NameKeyboardOpen = error == 0;
        return error;
    }

    public void HideNameKeyboard()
    {
        if (!NameKeyboardOpen) return;
        NameKeyboardOpen = false;
        ((delegate* unmanaged<void>)Slot(overlay, 77))();
    }
    public bool TryReadDashboardPointer(out PointF? point, out bool? down, out string? name, out bool keyboardClosed)
    {
        name = null;
        keyboardClosed = false;
        uint* data = stackalloc uint[16];
        while (((delegate* unmanaged<ulong, uint*, uint, byte>)Slot(overlay, 48))(dashboard, data, 64) != 0)
        {
            if (data[0] is 1200 or 1202)
            {
                // VREvent_Keyboard_t begins at byte 16 on Windows, with the token at byte 24.
                if (!NameKeyboardOpen || *(ulong*)(data + 6) != nameKeyboardToken) continue;
                NameKeyboardOpen = false;
                keyboardClosed = true;
                if (data[0] == 1202)
                {
                    Span<byte> text = stackalloc byte[129];
                    text.Clear();
                    fixed (byte* buffer = text)
                        ((delegate* unmanaged<byte*, uint, uint>)Slot(overlay, 76))(buffer, (uint)text.Length);
                    int length = text.IndexOf((byte)0);
                    name = System.Text.Encoding.UTF8.GetString(text[..(length < 0 ? text.Length : length)]);
                }
                point = null;
                down = null;
                return true;
            }
            if (NameKeyboardOpen) continue;
            if (data[0] is 304 or 501) // Focus leave or overlay hidden.
            {
                point = null;
                down = null;
                return true;
            }
            if (data[0] is not (300 or 301 or 302) || (data[0] != 300 && data[6] != 1)) continue;
            point = new PointF(*(float*)&data[4], DashboardPanel.Height - *(float*)&data[5]);
            down = data[0] == 300 ? null : data[0] == 301;
            return true;
        }
        point = default;
        down = null;
        return false;
    }
}
