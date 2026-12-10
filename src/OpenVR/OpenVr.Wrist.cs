// OpenVR wrist menu overlays: panel, cursor, highlight, outlines, grab outline, opacity.
using System.Diagnostics;
using System.Numerics;

internal sealed unsafe partial class OpenVr
{

    // ---- Wrist menu ----

    /// <summary>The hand that points at / grabs the wrist menu (the one without it).</summary>
    public WristMenuHand? WristPointer { get; set; }
    /// <summary>Arms the trigger "select" set for <see cref="WristPointer"/> (outside the dashboard, while pointing at the menu).</summary>
    public bool WristClickArmed { get; set; }
    /// <summary>Arms grabbing with Action (or grip) for <see cref="WristPointer"/> (inside the dashboard, near the menu).</summary>
    public bool WristGrabArmed { get; set; }
    private ActionSet wristClickSet, wristGrabSet;
    private ulong wristSelectAction, wristGrabAction, wristCursor;
    // The panel and the pressed-button sprite go in through shared D3D11 textures (like the dashboard), in place.
    // Only when that fails: two identical panel overlays, a new raw image goes into the hidden one, which is then swapped in,
    // so the visible panel is never the one being uploaded (raw uploads can show a blank frame).
    private DashboardTexture? wristPanelTexture, wristButtonTexture;
    private long nextWristPanelTextureTry, nextWristButtonTextureTry;
    private readonly ulong[] wristPanels = new ulong[2];
    private readonly bool[] wristPanelVisible = new bool[2];
    private int wristFront;
    private bool wristShown, wristCursorVisible, wristInitialized;
    private uint wristDevice = uint.MaxValue, wristCursorDevice = uint.MaxValue;
    private float wristWidth = float.NaN, wristCursorWidth = float.NaN;
    private Matrix34 wristRelative, wristCursorRelative;
    private Size wristTexture;

    /// <summary>Refreshes action state while the dashboard is open (the main loop stops calling ReadControls then).</summary>
    public void PumpInput() => UpdateActionSets(turnSetActive, turnSetCapture);

    /// <summary>
    /// Select (trigger) and grab (Action, or grip if SteamVR delivers it) for the pointing hand.
    /// Active is 0 until the armed set has been through an input update, or when SteamVR delivers no input.
    /// </summary>
    public (DigitalAction Select, DigitalAction Grab) ReadWristButtons()
    {
        var select = WristClickArmed ? ReadDigitalAction(wristSelectAction, "Read wrist menu select") : default;
        if (!WristGrabArmed) return (select, default);
        var action = ReadDigitalAction(teleportAction, "Read wrist menu grab (Action)");
        var grip = ReadDigitalAction(wristGrabAction, "Read wrist menu grab (grip)");
        var grab = new DigitalAction
        {
            Active = (byte)(action.Active | grip.Active),
            Pressed = (byte)(action.Held || grip.Held ? 1 : 0)
        };
        return (select, grab);
    }

    /// <summary>Standing-space pose of a hand controller.</summary>
    public TrackedPose HandPose(WristMenuHand hand)
    {
        if (hand == WristMenuHand.Off) return default;
        uint index = ((delegate* unmanaged<int, uint>)Slot(system, 18))(hand == WristMenuHand.Left ? 1 : 2);
        if (index is 0 or >= 64) return default;
        TrackedPose* poses = stackalloc TrackedPose[64];
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(Standing, 0, poses, index + 1);
        return poses[index];
    }

    public uint HandIndex(WristMenuHand hand) => hand == WristMenuHand.Off ? uint.MaxValue :
        ((delegate* unmanaged<int, uint>)Slot(system, 18))(hand == WristMenuHand.Left ? 1 : 2);

    /// <summary>The pointing ray for a hand: its aim (tip) pose when bound, otherwise the raw controller pose.</summary>
    public TrackedPose PointerPose(WristMenuHand hand)
    {
        var aim = AimPose(Standing, hand == WristMenuHand.Left ? leftHandSource : rightHandSource);
        return aim.Tracked ? aim : HandPose(hand);
    }

    /// <summary>
    /// Shows the wrist menu attached to a controller. Pass pixels (RGBA, <paramref name="texture"/> in size) only when the image
    /// changed: they go into the front panel through a shared texture; only if that fails they are uploaded raw to the hidden
    /// panel, which is then shown before the old one is hidden. The overlay is
    /// <paramref name="width"/> metres wide whatever the texture size, so a bigger grid just needs a bigger width.
    /// <paramref name="texture"/> is the layout's texture size (the laser's mouse coordinates); the pixels are
    /// <paramref name="upload"/> in size (the same unless the grid is scaled down, see <see cref="WristLayout.UploadSize"/>).
    /// </summary>
    public void ShowWristMenu(uint device, Matrix34 relative, float width, byte[]? rgba, Size texture, Size? upload = null)
    {
        var pixelSize = upload ?? texture;
        if (!wristInitialized)
        {
            try
            {
                wristPanels[0] = CreateAimOverlay(".wrist", "Wrist menu");
                wristPanels[1] = CreateAimOverlay(".wrist-b", "Wrist menu (buffer)");
                foreach (ulong panel in wristPanels)
                {
                    // Mouse input: the dashboard laser can press on the menu to move it (SetOverlayInputMethod / MouseScale).
                    Check(((delegate* unmanaged<ulong, int, int>)Slot(overlay, 50))(panel, 1), "Enable wrist menu laser input");
                    // SetOverlayFlag (IVROverlay_028 slot 11) SendVRSmoothScrollEvents: the joystick under the laser resizes it.
                    Check(((delegate* unmanaged<ulong, int, byte, int>)Slot(overlay, 11))(panel, 131072, 1), "Enable wrist menu scrolling");
                }
                ApplyWristOpacity();
            }
            catch
            {
                // Atomic: destroy whatever was created and zero the handles, so the next call starts from scratch.
                for (int i = 0; i < wristPanels.Length; i++)
                {
                    if (wristPanels[i] != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristPanels[i]);
                    colorSpaces.Forget(wristPanels[i]);
                    wristPanels[i] = 0;
                    wristPanelVisible[i] = false;
                }
                throw;
            }
            wristInitialized = true;
            rgba ??= new byte[pixelSize.Width * pixelSize.Height * 4];
            wristShown = false;
            wristFront = 0;
            wristTexture = Size.Empty;
            wristWidth = float.NaN;
            wristDevice = uint.MaxValue;
        }
        if (texture != wristTexture)
        {
            var scale = new Vector2(texture.Width, texture.Height);
            foreach (ulong panel in wristPanels)
                Check(((delegate* unmanaged<ulong, Vector2*, int>)Slot(overlay, 52))(panel, &scale), "Set wrist menu input scale");
            wristTexture = texture;
        }
        if (width != wristWidth)
        {
            foreach (ulong panel in wristPanels)
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(panel, width), "Size wrist menu");
            wristWidth = width;
        }
        if (device != wristDevice || relative != wristRelative)
        {
            // SetOverlayTransformTrackedDeviceRelative (IVROverlay_028 slot 35), on both so a swap never jumps.
            foreach (ulong panel in wristPanels)
                Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(panel, device, &relative), "Attach wrist menu");
            wristDevice = device;
            wristRelative = relative;
        }
        if (rgba is not null && TrySubmitWristTexture(ref wristPanelTexture, ref nextWristPanelTextureTry, wristPanels[wristFront], rgba, pixelSize.Width, pixelSize.Height))
            wristShown = true;
        else if (rgba is not null)
        {
            int back = wristShown ? 1 - wristFront : wristFront;
            UploadAimTexture(wristPanels[back], rgba, (uint)pixelSize.Width, (uint)pixelSize.Height);
            SetAimVisible(wristPanels[back], ref wristPanelVisible[back], true);
            if (back != wristFront) SetAimVisible(wristPanels[wristFront], ref wristPanelVisible[wristFront], false);
            wristFront = back;
            wristShown = true;
        }
        SetAimVisible(wristPanels[wristFront], ref wristPanelVisible[wristFront], true);
    }

    /// <summary>
    /// Submits RGBA pixels to an overlay through a shared texture (created on demand, retried 5 s after a failure).
    /// False on any failure: the texture is dropped and the caller uploads raw pixels.
    /// </summary>
    private bool TrySubmitWristTexture(ref DashboardTexture? texture, ref long nextTry, ulong handle, byte[] rgba, int width, int height)
    {
        if (texture is null)
        {
            if (AppClock.Ms < nextTry) return false;
            nextTry = AppClock.Ms + 5000;
            texture = DashboardTexture.TryCreate(dashboardAdapter, width, height);
            if (texture is null) return false;
        }
        try
        {
            // Wrist pixels are RGBA, the texture is BGRA: one pass into the reusable buffer, the caller's pixels stay as they are.
            int length = rgba.Length;
            if (wristBgra.Length < length) wristBgra = new byte[length];
            DashboardPanel.RgbaToBgra(rgba, wristBgra);
            nint shared = texture.Upload(wristBgra, length, width, height);
            if (shared != 0)
            {
                if (colorSpaces.NeedsSend(handle)) ((delegate* unmanaged<ulong, int, int>)Slot(overlay, 28))(handle, 1); // Gamma color space, once per overlay
                var native = new OverlayTexture(shared, 0, 1);
                if (((delegate* unmanaged<ulong, OverlayTexture*, int>)Slot(overlay, 60))(handle, &native) == 0)
                    return true;
            }
        }
        catch (Exception exception) when (exception is not ArgumentException)
        {
            Trace.WriteLine("Wrist shared texture failed: " + exception.Message);
        }
        Trace.WriteLine("SteamVR shared wrist texture submission failed. Falling back to raw pixels.");
        texture.Dispose();
        texture = null;
        nextTry = AppClock.Ms + 5000;
        return false;
    }

    // Reusable BGRA buffer of the shared texture uploads (all calls are on the UI thread) and the overlays that already have the Gamma colour space.
    private byte[] wristBgra = [];
    private readonly OverlayColorSpaces colorSpaces = new();

    /// <summary>Pointer dot on the wrist menu; attached to the same controller so it can't lag behind the panel.</summary>
    /// <summary>The accent version the wrist overlays are drawn for (held back while a slider drags the accent); set by the wrist update each tick.</summary>
    public int WristAccentVersion { get; set; }

    public void ShowWristCursor(uint device, Matrix34? relative, float width)
    {
        if (relative is not Matrix34 pose)
        {
            if (wristCursor != 0) SetAimVisible(wristCursor, ref wristCursorVisible, false);
            return;
        }
        if (wristCursor == 0 || wristCursorAccent != WristAccentVersion)
        {
            // Order 2 (SetOverlaySortOrder): draw above the panel. The fields are set only when every step worked, so a failed try runs again whole.
            ulong handle = wristCursor != 0 ? wristCursor : CreateOrderedOverlay(".wrist-cursor", "Wrist menu pointer", 2, false);
            try { UploadAimTexture(handle, WristMenu.RenderCursor(), WristMenu.CursorTextureSize, WristMenu.CursorTextureSize); }
            catch { if (wristCursor == 0) DestroyOverlay(handle); throw; }
            wristCursor = handle;
            wristCursorAccent = WristAccentVersion;
        }
        if (width != wristCursorWidth)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristCursor, width), "Size wrist menu pointer");
            wristCursorWidth = width;
        }
        if (device != wristCursorDevice || pose != wristCursorRelative)
        {
            Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristCursor, device, &pose), "Place wrist menu pointer");
            wristCursorDevice = device;
            wristCursorRelative = pose;
        }
        SetAimVisible(wristCursor, ref wristCursorVisible, true);
    }

    internal const int WristHighlightRows = WristLayout.MaxRows * 2;
    /// <summary>Index of the hover overlay of a menu row (0 = top) and button width in cells (1 or 2): row * 2 + span - 1.</summary>
    internal static int WristHighlightIndex(int row, int span) => row * 2 + Math.Clamp(span, 1, 2) - 1;
    private readonly ulong[] wristHighlights = new ulong[WristHighlightRows]; // one per (menu row, span): row * 2 + span - 1, so each size keeps its texture
    private readonly bool[] wristHighlightVisible = new bool[WristHighlightRows];
    private readonly Matrix34[] wristHighlightPose = new Matrix34[WristHighlightRows];
    private readonly float[] wristHighlightWidth = Enumerable.Repeat(float.NaN, WristHighlightRows).ToArray();
    private readonly uint[] wristHighlightDevice = Enumerable.Repeat(uint.MaxValue, WristHighlightRows).ToArray();
    private readonly Size[] wristHighlightSize = new Size[WristHighlightRows];
    private readonly int[] wristHighlightAccent = new int[WristHighlightRows];

    /// <summary>
    /// Hover highlight over one wrist menu button (item index), or none (-1). Normally only moves an overlay; its texture
    /// is re-uploaded only when the button size of its (row, span) overlay changes (i.e. when the layout changes) or the accent changes.
    /// The highlight of the pressed button moves with it (<paramref name="bob"/>).
    /// </summary>
    public void ShowWristHighlight(uint device, Matrix34 panelRelative, float panelWidth, int index, WristLayout layout, WristButtonBob bob)
    {
        var button = index < 0 ? Rectangle.Empty : layout.Bounds(index);
        int row = button.IsEmpty ? -1 : WristHighlightIndex(layout.RowOfSlot(index), layout.SpanOfSlot(index));
        if (row >= wristHighlights.Length) row = -1;
        for (int i = 0; i < wristHighlights.Length; i++)
        {
            if (i != row)
            {
                if (wristHighlights[i] != 0) SetAimVisible(wristHighlights[i], ref wristHighlightVisible[i], false);
                continue;
            }
            if (wristHighlights[i] == 0)
            {
                wristHighlights[i] = CreateOrderedOverlay($".wrist-hover-row{i}", "Wrist menu highlight", 1, true);
            }
            if (button.Size != wristHighlightSize[i] || wristHighlightAccent[i] != WristAccentVersion)
            {
                UploadAimTexture(wristHighlights[i], WristMenu.RenderHighlight(button.Size), (uint)button.Width, (uint)button.Height);
                wristHighlightSize[i] = button.Size;
                wristHighlightAccent[i] = WristAccentVersion;
            }
            float width = bob.Width(index, WristMenu.HighlightWidth(panelWidth, index, layout));
            if (width != wristHighlightWidth[i])
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristHighlights[i], width), "Size wrist menu highlight");
                wristHighlightWidth[i] = width;
            }
            var pose = bob.Pose(index, WristMenu.HighlightPose(panelRelative, panelWidth, index, layout));
            if (device != wristHighlightDevice[i] || pose != wristHighlightPose[i])
            {
                Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristHighlights[i], device, &pose), "Place wrist menu highlight");
                wristHighlightDevice[i] = device;
                wristHighlightPose[i] = pose;
            }
            SetAimVisible(wristHighlights[i], ref wristHighlightVisible[i], true);
        }
    }

    /// <summary>
    /// Next dashboard-laser press or release on the wrist menu, with the controller that sent it.
    /// Only real button events count: focus-leave and hidden events must not end a grab.
    /// </summary>
    public bool TryReadWristLaser(out bool down, out uint device) => TryReadWristLaser(out down, out device, out _);

    /// <summary>
    /// Like <see cref="TryReadWristLaser(out bool, out uint)"/>, but also reports joystick scrolling under the laser:
    /// for a scroll event, <paramref name="scrollX"/> is non-zero (right positive) and <paramref name="down"/> is false.
    /// </summary>
    public bool TryReadWristLaser(out bool down, out uint device, out float scrollX)
    {
        uint* data = stackalloc uint[16];
        foreach (ulong panel in wristPanels)
        {
            if (panel == 0) continue;
            while (((delegate* unmanaged<ulong, uint*, uint, byte>)Slot(overlay, 48))(panel, data, 64) != 0)
            {
                device = data[1];
                if (data[0] is (301 or 302) && data[6] == 1) { down = data[0] == 301; scrollX = 0; return true; }
                if (data[0] == 309 && *(float*)&data[4] is float x && x != 0) { down = false; scrollX = x; return true; } // VREvent_ScrollSmooth
            }
        }
        down = false;
        device = uint.MaxValue;
        scrollX = 0;
        return false;
    }

    private ulong wristGrabOutline;
    private int wristGrabOutlineAccent, wristCursorAccent;
    private bool wristGrabOutlineVisible;
    private float wristGrabOutlineWidth = float.NaN;
    private uint wristGrabOutlineDevice = uint.MaxValue;
    private Matrix34 wristGrabOutlinePose;
    private Size wristGrabOutlineSize;

    /// <summary>Accent-colored outline over the panel while it is grabbed (null hides it).</summary>
    public void ShowWristGrabOutline(uint device, Matrix34? panelRelative, float width, Size texture)
    {
        if (panelRelative is not Matrix34 relative)
        {
            if (wristGrabOutline != 0) SetAimVisible(wristGrabOutline, ref wristGrabOutlineVisible, false);
            return;
        }
        if (wristGrabOutline == 0 || wristGrabOutlineAccent != WristAccentVersion || wristGrabOutlineSize != texture)
        {
            // The fields are set only when every step worked, so a failed try runs again whole.
            ulong handle = wristGrabOutline != 0 ? wristGrabOutline : CreateOrderedOverlay(".wrist-grab", "Wrist menu grab outline", 1, true);
            try { UploadAimTexture(handle, WristMenu.RenderGrabOutline(texture), (uint)texture.Width, (uint)texture.Height); }
            catch { if (wristGrabOutline == 0) DestroyOverlay(handle); throw; }
            wristGrabOutline = handle;
            wristGrabOutlineAccent = WristAccentVersion;
            wristGrabOutlineSize = texture;
        }
        if (width != wristGrabOutlineWidth)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristGrabOutline, width), "Size wrist menu grab outline");
            wristGrabOutlineWidth = width;
        }
        var pose = WristMenu.InFront(relative, .001f);
        if (device != wristGrabOutlineDevice || pose != wristGrabOutlinePose)
        {
            Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristGrabOutline, device, &pose), "Place wrist menu grab outline");
            wristGrabOutlineDevice = device;
            wristGrabOutlinePose = pose;
        }
        SetAimVisible(wristGrabOutline, ref wristGrabOutlineVisible, true);
    }

    private ulong wristButton;
    private bool wristButtonVisible, wristButtonLoaded;
    private float wristButtonWidth = float.NaN;
    private uint wristButtonDevice = uint.MaxValue;
    private Matrix34 wristButtonPose;

    /// <summary>
    /// The pressed wrist menu button as its own overlay while it bobs (the panel image is drawn without it). A new image
    /// (<paramref name="rgba"/>, <see cref="WristMenu.ButtonTextureSize"/>) is uploaded only when given; otherwise only width and pose move.
    /// A slot below 0 hides it.
    /// </summary>
    public void ShowWristButton(uint device, Matrix34 panelRelative, float panelWidth, int slot, WristLayout layout, byte[]? rgba, WristButtonBob bob)
    {
        if (slot < 0 || layout.Bounds(slot).IsEmpty)
        {
            if (wristButton != 0) SetAimVisible(wristButton, ref wristButtonVisible, false);
            return;
        }
        if (wristButton == 0)
        {
            wristButton = CreateOrderedOverlay(".wrist-button", "Wrist menu pressed button", 1, true);
        }
        if (rgba is not null)
        {
            var texture = WristMenu.ButtonTextureSize(layout, slot);
            if (!TrySubmitWristTexture(ref wristButtonTexture, ref nextWristButtonTextureTry, wristButton, rgba, texture.Width, texture.Height))
                UploadAimTexture(wristButton, rgba, (uint)texture.Width, (uint)texture.Height);
            wristButtonLoaded = true;
        }
        if (!wristButtonLoaded)
        {
            SetAimVisible(wristButton, ref wristButtonVisible, false); // never show an empty overlay
            return;
        }
        float width = bob.Width(slot, WristMenu.SelectedOutlineWidth(panelWidth, slot, layout));
        if (width != wristButtonWidth)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristButton, width), "Size wrist menu pressed button");
            wristButtonWidth = width;
        }
        var pose = bob.Pose(slot, WristMenu.ButtonPose(panelRelative, panelWidth, slot, layout));
        if (device != wristButtonDevice || pose != wristButtonPose)
        {
            Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristButton, device, &pose), "Place wrist menu pressed button");
            wristButtonDevice = device;
            wristButtonPose = pose;
        }
        SetAimVisible(wristButton, ref wristButtonVisible, true);
    }

    private readonly ulong[] wristOutlines = new ulong[WristLayout.MaxOutlines];
    private readonly bool[] wristOutlineVisible = new bool[WristLayout.MaxOutlines];
    private readonly Size[] wristOutlineSize = new Size[WristLayout.MaxOutlines];
    private readonly int[] wristOutlineAccent = new int[WristLayout.MaxOutlines];
    private readonly float[] wristOutlineWidth = Enumerable.Repeat(float.NaN, WristLayout.MaxOutlines).ToArray();
    private readonly float[] wristOutlineAlpha = new float[WristLayout.MaxOutlines];
    private readonly uint[] wristOutlineDevice = Enumerable.Repeat(uint.MaxValue, WristLayout.MaxOutlines).ToArray();
    private readonly Matrix34[] wristOutlinePose = new Matrix34[WristLayout.MaxOutlines];

    /// <summary>
    /// The selected wrist menu buttons (the first <paramref name="count"/> entries of <paramref name="slots"/>) as their own overlays:
    /// only the frame (ring and glow, transparent inside). They keep their own opacity: the panel (face and label) can be transparent while the frames stay visible,
    /// and they still fade with the hide-at-angle fade. Overlays beyond the count are hidden.
    /// The slots must be the WristMenu.SelectedSlots set for the same mode, pattern and toggles as the panel: the panel leaves the frame of exactly those buttons out (WristMenu.CoveredSlots).
    /// </summary>
    public void ShowWristOutlines(uint device, Matrix34 panelRelative, float panelWidth, int[] slots, int count, WristLayout layout, float alpha, WristButtonBob bob)
    {
        for (int i = 0; i < wristOutlines.Length; i++)
        {
            var button = i < count ? layout.Bounds(slots[i]) : Rectangle.Empty;
            if (button.IsEmpty)
            {
                if (wristOutlines[i] != 0) SetAimVisible(wristOutlines[i], ref wristOutlineVisible[i], false);
                continue;
            }
            int slot = slots[i];
            if (wristOutlines[i] == 0)
            {
                wristOutlines[i] = CreateOrderedOverlay($".wrist-outline{i}", "Wrist menu selected outline", 1, false);
                wristOutlineAlpha[i] = float.NaN;
            }
            // The overlay is only the frame, transparent inside: the lit face and the label are in the panel (see WristMenu.Render), so the texture depends on size and accent only.
            if (button.Size != wristOutlineSize[i] || wristOutlineAccent[i] != WristAccentVersion)
            {
                UploadAimTexture(wristOutlines[i], WristMenu.RenderSelectedOutline(button.Size), (uint)(button.Width + 2 * WristMenu.OutlinePad), (uint)(button.Height + 2 * WristMenu.OutlinePad));
                wristOutlineSize[i] = button.Size;
                wristOutlineAccent[i] = WristAccentVersion;
            }
            float width = bob.Width(slot, WristMenu.SelectedOutlineWidth(panelWidth, slot, layout));
            if (width != wristOutlineWidth[i])
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristOutlines[i], width), "Size wrist menu selected outline");
                wristOutlineWidth[i] = width;
            }
            var pose = WristMenu.HighlightPose(panelRelative, panelWidth, slot, layout);
            pose = WristMenu.Multiply(pose, Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 0, -.0005f))); // behind the hover highlight (HighlightPose), still in front of the panel
            pose = bob.Pose(slot, pose);
            if (device != wristOutlineDevice[i] || pose != wristOutlinePose[i])
            {
                Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(wristOutlines[i], device, &pose), "Place wrist menu selected outline");
                wristOutlineDevice[i] = device;
                wristOutlinePose[i] = pose;
            }
            if (alpha != wristOutlineAlpha[i])
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(wristOutlines[i], alpha), "Fade wrist menu selected outline");
                wristOutlineAlpha[i] = alpha;
            }
            SetAimVisible(wristOutlines[i], ref wristOutlineVisible[i], true);
        }
    }

    private float wristAlpha = 1;
    private bool wristAlphaApplied = true; // false while the last ApplyWristOpacity did not finish: the same value is applied again

    /// <summary>Opacity of the wrist menu panel, highlight and grab outline (the pointer dot stays solid).</summary>
    public void SetWristOpacity(float alpha)
    {
        if (alpha == wristAlpha && wristAlphaApplied) return;
        wristAlpha = alpha;
        wristAlphaApplied = false;
        ApplyWristOpacity();
        wristAlphaApplied = true;
    }

    private void ApplyWristOpacity()
    {
        // SetOverlayAlpha (IVROverlay_028 slot 16).
        foreach (ulong handle in wristPanels.Concat(wristHighlights).Append(wristGrabOutline).Append(wristButton).Append(wristInfoBar))
            if (handle != 0) Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(handle, wristAlpha), "Fade wrist menu");
    }


    public void HideWristMenu()
    {
        for (int i = 0; i < wristOutlines.Length; i++)
            if (wristOutlines[i] != 0) SetAimVisible(wristOutlines[i], ref wristOutlineVisible[i], false);
        if (wristGrabOutline != 0) SetAimVisible(wristGrabOutline, ref wristGrabOutlineVisible, false);
        if (wristButton != 0) SetAimVisible(wristButton, ref wristButtonVisible, false);
        HideWristInfoBar();
        for (int i = 0; i < wristHighlights.Length; i++)
            if (wristHighlights[i] != 0) SetAimVisible(wristHighlights[i], ref wristHighlightVisible[i], false);
        for (int i = 0; i < wristPanels.Length; i++)
            if (wristPanels[i] != 0) SetAimVisible(wristPanels[i], ref wristPanelVisible[i], false);
        if (wristCursor != 0) SetAimVisible(wristCursor, ref wristCursorVisible, false);
    }
}

/// <summary>The overlay handles that already have the Gamma colour space: it is sent once per overlay, and again for a new overlay (a destroyed handle is forgotten).</summary>
internal sealed class OverlayColorSpaces
{
    private readonly HashSet<ulong> sent = [];

    /// <summary>True the first time for a handle (send the colour space now).</summary>
    public bool NeedsSend(ulong handle) => sent.Add(handle);

    public void Forget(ulong handle) => sent.Remove(handle);
}
