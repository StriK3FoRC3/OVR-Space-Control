// Main window: wrist menu update, wrist toggles, scrolling and the wrist editor drag (the lit reroll tracker runs first in UpdateWristMenuCore).
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>
    /// Wrist menu: attached to one controller, pointed at with the other.
    /// Outside the SteamVR dashboard it can only be clicked (trigger); inside it, it can only be moved (grip).
    /// </summary>
    private void UpdateWristMenu(OpenVr vr, bool dashboardVisible)
    {
        if (wristFailed && !wristRetry.MayRun(AppClock.Ms)) return; // a failed wrist menu is tried again after WristRetryMs
        try
        {
            UpdateWristMenuCore(vr, dashboardVisible);
            if (wristFailed)
            {
                wristFailed = false;
                wristRetry.Clear();
                if (status.StartsWith("Wrist menu unavailable", StringComparison.Ordinal)) status = ready = "Ready to play.";
            }
        }
        catch (InvalidOperationException exception)
        {
            // Never let the optional wrist menu take down the SteamVR connection.
            wristFailed = true;
            wristLitShown = wristInfoLitShown = false;
            wristRetry.Fail(AppClock.Ms);
            ready = status = $"Wrist menu unavailable. {exception.Message}";
            DebugLog.ErrorLimited("Wrist menu failed", exception);
            wristPointedBlend = 0;
            wristImageOwner = null; // a retry must send the panel image again
            wristImageKey = default;
            wristPanelCache.Clear();
            wristInfoGate.Clear(); // a retry must send the info bar image again
            try { DisarmWristInput(vr); vr.HideWristMenu(); } catch (InvalidOperationException) { }
        }
    }

    private void DisarmWristInput(OpenVr vr)
    {
        vr.WristClickArmed = vr.WristGrabArmed = false;
        vr.WristPointer = null;
        wristStatus = null;
        wristSelectWasHeld = wristGrabWasHeld = true;
        if (wristGrabOffset is not null)
        {
            wristGrabOffset = null;
            saveSettingsAt = AppClock.Ms + 250;
        }
    }

    /// <summary>Loads every wrist menu setting except which hand wears it.</summary>
    private void ApplyWristSettings(AppSettings saved)
    {
        wristMenuSizePercent = Math.Clamp(saved.WristMenuSizePercent, WristMenu.MinSizePercent, WristMenu.MaxSizePercent);
        wristSizeExact = wristMenuSizePercent;
        wristMenuTransparency = Math.Clamp(saved.WristMenuTransparency, 0, WristMenu.MaxTransparency);
        wristMenuHideAngle = saved.WristMenuHideAngle <= 0 ? 0 : Math.Clamp(saved.WristMenuHideAngle, WristMenu.MinHideAngle, WristMenu.MaxHideAngle);
        wristLeftPose = WristMenu.Sanitize(saved.WristMenuLeftPose);
        wristRightPose = WristMenu.Sanitize(saved.WristMenuRightPose);
        wristMenuPointedTransparency = WristMenu.LimitPointed(saved.WristMenuPointedTransparency, wristMenuTransparency);
        wristOutlineAlways = saved.WristMenuOutlineAlwaysVisible;
        wristButtonBackground = saved.WristMenuButtonBackground;
        wristShowTime = saved.WristMenuShowTime;
        wristShowCoordinates = saved.WristMenuShowCoordinates;
        // Files from before the grid have no slots: the old order, hidden modes and shown patterns become the first cells.
        (wristColumns, wristRows, wristSlots) = WristLayout.Restore(saved.WristMenuColumns, saved.WristMenuRows, saved.WristMenuSlots,
            saved.WristMenuOrder, saved.WristMenuHiddenModes, saved.WristMenuShownPatterns);
        RebuildWristLayout();
        wristGrabOffset = null;
        wristFade = 1;
        wristPointedBlend = 0;
    }

    private Matrix34 WristRelativePose => (wristMenuHand == WristMenuHand.Left ? wristLeftPose : wristRightPose) ?? WristMenu.DefaultPose(wristMenuHand);

    private void UpdateWristMenuCore(OpenVr vr, bool dashboardVisible)
    {
        var toggles = WristToggles(); // once per update
        TrackWristLit(toggles); // first: a button that turned on while the menu was hidden still gets its new pattern, before anything is drawn
        InterfaceStyle.SetAccent(playSpaceCenterColor, accentColor2);
        // A slider drag changes the accent every frame: the wrist textures follow it only a few times a second.
        int accentShown = wristAccentGate.Version(InterfaceStyle.AccentVersion, AppClock.Ms);
        vr.WristAccentVersion = accentShown;
        wristStatus = null;
        wristLitShown = wristInfoLitShown = false; // set again below once the menu is really shown
        uint device = vr.HandIndex(wristMenuHand);
        var wrist = vr.HandPose(wristMenuHand);
        // An empty menu (every cell cleared in the editor) has nothing to show, so the overlay stays hidden.
        if (wristMenuHand == WristMenuHand.Off || device is 0 or >= 64 || !wrist.Tracked || wristLayout.Entries.Count == 0)
        {
            DisarmWristInput(vr);
            vr.HideWristMenu();
            wristBob.Reset();
            wristPointedBlend = 0;
            return;
        }

        var pointerHand = wristMenuHand == WristMenuHand.Left ? WristMenuHand.Right : WristMenuHand.Left;
        vr.WristPointer = pointerHand;
        // While the dashboard is open the main loop no longer updates input; do it here so Action is readable.
        if (dashboardVisible) vr.PumpInput();
        var (select, grab) = vr.ReadWristButtons();

        float width = WristMenu.WidthFor(wristMenuSizePercent, wristLayout);
        Matrix34 relative = WristRelativePose;
        Matrix34 panel = WristMenu.Multiply(wrist.Matrix, relative);
        // Hide at angle fades the menu out as it turns away from the eyes (never while it is being held).
        var head = vr.StandingHeadPose();
        long fadeNow = AppClock.Ms;
        float fadeSeconds = Math.Clamp((fadeNow - wristFadeTick) / 1000f, 0, .1f);
        wristFadeTick = fadeNow;
        float fadeTarget = wristGrabOffset is not null || !head.Tracked ? 1
            : WristMenu.AngleFade(wristMenuHideAngle, WristMenu.ViewAngle(panel, head.Matrix.Position));
        wristFade = WristMenu.StepFade(wristFade, fadeTarget, fadeSeconds);
        if (wristFade <= .001f)
        {
            DisarmWristInput(vr);
            vr.HideWristMenu();
            wristBob.Reset();
            wristPointedBlend = 0;
            while (vr.TryReadWristLaser(out _, out _)) { }
            return;
        }
        bool clickable = wristFade >= WristMenu.ClickableFade || wristGrabOffset is not null;
        var pointer = vr.PointerPose(pointerHand);
        var hit = pointer.Tracked && clickable ? WristMenu.Intersect(panel, width, WristMenu.HeightFor(width, wristLayout), pointer.Matrix.Position, pointer.Matrix.Forward) : null;
        wristPointedBlend = WristMenu.StepPointedBlend(wristPointedBlend, hit is not null, fadeSeconds);
        float baseOpacity = WristMenu.BaseOpacity(wristMenuTransparency, wristMenuPointedTransparency, wristPointedBlend);
        vr.SetWristOpacity(MathF.Round(baseOpacity * wristFade * 100) / 100);
        int hover = -1;
        Vector2? cursor = null;

        if (dashboardVisible)
        {
            // Move only. Two ways to grab: press the SteamVR laser on the menu (trigger, delivered as overlay mouse
            // events, which SteamVR always sends while the dashboard is open), or hold Action near it if SteamVR passes
            // Action through. The menu then follows the grabbing controller until release.
            wristBob.Reset(); // the menu stays steady while it is moved
            vr.WristClickArmed = false;
            wristSelectWasHeld = true;
            var hand = vr.HandPose(pointerHand);
            bool laserPressed = false, laserReleased = false;
            uint laserDevice = uint.MaxValue;
            long tick = AppClock.Ms;
            while (vr.TryReadWristLaser(out bool down, out uint sender, out float scrollX))
            {
                if (scrollX != 0)
                {
                    // Joystick under the laser: only the direction counts, the speed is fixed so resizing is slow and even.
                    wristResizeDirection = Math.Sign(scrollX);
                    wristResizeUntil = tick + 150;
                }
                else if (down) { laserPressed = true; laserReleased = false; laserDevice = sender; }
                else laserReleased = true;
            }
            float seconds = Math.Clamp((tick - wristResizeTick) / 1000f, 0, .05f);
            wristResizeTick = tick;
            if (tick < wristResizeUntil)
            {
                wristSizeExact = Math.Clamp(wristSizeExact + wristResizeDirection * WristResizePercentPerSecond * seconds,
                    WristMenu.MinSizePercent, WristMenu.MaxSizePercent);
                int resized = (int)MathF.Round(wristSizeExact);
                if (resized != wristMenuSizePercent)
                {
                    wristMenuSizePercent = resized;
                    width = WristMenu.WidthFor(wristMenuSizePercent, wristLayout);
                    saveSettingsAt = tick + 500;
                    RefreshPanel();
                }
                wristStatus = $"Wrist menu size {wristMenuSizePercent}%. Joystick right: bigger, left: smaller.";
            }
            bool actionPressed = grab.Held && !wristGrabWasHeld;

            if (wristGrabOffset is Matrix34 offset)
            {
                var holder = wristGrabByLaser ? vr.DevicePose(wristGrabDevice) : hand;
                bool holding = wristGrabByLaser ? !laserReleased : grab.Held;
                if (holding && holder.Tracked)
                {
                    relative = WristMenu.Multiply(WristMenu.Inverse(wrist.Matrix), WristMenu.Multiply(holder.Matrix, offset));
                    if (wristMenuHand == WristMenuHand.Left) wristLeftPose = relative; else wristRightPose = relative;
                    wristStatus = wristGrabByLaser ? "Moving the wrist menu. Release the trigger to place it." : "Moving the wrist menu. Release Action to place it.";
                }
                else
                {
                    wristGrabOffset = null;
                    saveSettingsAt = AppClock.Ms + 250;
                }
            }
            else if (laserPressed && !laserReleased)
            {
                var holder = vr.DevicePose(laserDevice);
                if (!holder.Tracked) { holder = hand; laserDevice = vr.HandIndex(pointerHand); }
                if (holder.Tracked)
                {
                    wristGrabOffset = WristMenu.Multiply(WristMenu.Inverse(holder.Matrix), panel);
                    wristGrabByLaser = true;
                    wristGrabDevice = laserDevice;
                }
            }
            else if (actionPressed && hand.Tracked)
            {
                bool near = hit is not null || Vector3.Distance(hand.Matrix.Position, panel.Position) < Math.Max(.2f, width);
                if (near)
                {
                    wristGrabOffset = WristMenu.Multiply(WristMenu.Inverse(hand.Matrix), panel);
                    wristGrabByLaser = false;
                }
            }
            bool reachable = hand.Tracked && (hit is not null || Vector3.Distance(hand.Matrix.Position, panel.Position) < Math.Max(.3f, width * 1.5f));
            vr.WristGrabArmed = reachable || wristGrabOffset is not null && !wristGrabByLaser;
            wristGrabWasHeld = grab.Active == 0 || grab.Held;
            if (wristGrabOffset is null && reachable)
                wristStatus = "Point the laser at the wrist menu and hold the trigger to move it.";
        }
        else
        {
            // Click only. A grab interrupted by closing the dashboard is kept where it was.
            if (wristGrabOffset is not null) DisarmWristInput(vr);
            while (vr.TryReadWristLaser(out _, out _)) { } // discard leftovers from the dashboard
            vr.WristPointer = pointerHand;
            vr.WristGrabArmed = false;
            wristGrabWasHeld = true;
            if (hit is { } aimed)
            {
                cursor = aimed.Uv;
                hover = WristHoverable(wristLayout.HitTest(aimed.Uv), toggles);
            }
            vr.WristClickArmed = hit is not null;
            bool clicked = select.Held && !wristSelectWasHeld;
            wristSelectWasHeld = select.Active == 0 || select.Held;
            if (clicked && hover >= 0)
            {
                ClickWristSlot(hover);
                // The click may have switched the mode or a toggle: a button that just turned on gets its new pattern now, and the picture below shows the new state.
                toggles = WristToggles();
                TrackWristLit(toggles);
            }
        }

        // Press bob: only the clicked button moves. While it runs, that button is its own overlay (a sprite) and the panel
        // image is drawn without it; the menu itself stays still. Hit testing, grabbing and the saved poses keep relative / width.
        // Its own fine clock: the tick counter moves in ~16 ms jumps, which makes a 45 ms dip look steppy.
        long bobNow = System.Diagnostics.Stopwatch.GetTimestamp();
        float bobSeconds = Math.Clamp((float)System.Diagnostics.Stopwatch.GetElapsedTime(wristBobStamp, bobNow).TotalSeconds, 0, .1f);
        wristBobStamp = bobNow;
        wristBob.Step(bobSeconds);
        if (wristBob.Active && (uint)wristBob.Slot >= (uint)wristLayout.Entries.Count) wristBob.Reset(); // the layout changed under the bob
        var buttonBob = wristBob.Button(WristMenu.WidthFor(wristMenuSizePercent));
        int bobSlot = buttonBob.Slot;

        // The panel image only changes with the mode. Hover highlight, pointer and grab outline are separate overlays
        // that just move: hovering never re-uploads the panel, and grabbing never swaps panel copies (a swap moves the
        // laser's focus to the other copy, which used to end the grab immediately).
        // The toggle states are part of the key, so the panel is drawn again when one changes (and not on any other tick).
        // The bobbing slot is part of it too: the panel and the button sprite are always made together from the same state.
        TeleportMode? shownMode = WristShownMode;
        var key = WristImageKeyNow(shownMode, accentShown, toggles, bobSlot);
        // A lit button moves with the pattern clock. The time is not part of the key: a new time only draws the lit buttons again (0 when nothing is lit or animation is off).
        wristLitShown = animatePatterns && WristMenu.AnyLit(shownMode, wristLayout, ActivePatternKey, toggles);
        long patternTime = wristLitShown ? LitPattern.Time : 0;
        byte[]? image = null, pressed = null;
        if (!ReferenceEquals(wristImageOwner, vr) || wristImageKey != key)
        {
            image = WristMenu.Render(key.Mode, wristLayout, key.Pattern, drawOutline: !wristOutlineAlways, toggles, drawBackground: key.Background, omitSlot: bobSlot, cache: wristLitShown ? wristPanelCache : null);
            pressed = bobSlot >= 0 ? WristMenu.RenderButton(key.Mode, wristLayout, bobSlot, key.Pattern, drawOutline: !wristOutlineAlways, toggles) : null;
            // A render without the cache leaves the old picture in it: drop it, or the next lit step (animation back on, same key) would patch that.
            if (!wristLitShown) wristPanelCache.Clear();
            wristImageKey = key;
            wristImageOwner = vr;
            wristImageTime = patternTime;
        }
        else if (patternTime != wristImageTime)
        {
            // Only the pattern time moved: the lit buttons are drawn again over the cached panel (a full render when the cache has none).
            image = WristMenu.RenderLitStep(wristPanelCache)
                ?? WristMenu.Render(key.Mode, wristLayout, key.Pattern, drawOutline: !wristOutlineAlways, toggles, drawBackground: key.Background, omitSlot: bobSlot, cache: wristLitShown ? wristPanelCache : null);
            pressed = bobSlot >= 0 ? WristMenu.RenderButton(key.Mode, wristLayout, bobSlot, key.Pattern, drawOutline: !wristOutlineAlways, toggles) : null;
            if (!wristLitShown) wristPanelCache.Clear();
            wristImageTime = patternTime;
        }
        // Sprite first when the bob starts (no empty hole), panel first when it ends (no gap).
        if (bobSlot >= 0) vr.ShowWristButton(device, relative, width, bobSlot, wristLayout, pressed, buttonBob);
        vr.ShowWristMenu(device, relative, width, image, wristLayout.TextureSize, wristLayout.UploadSize);
        if (bobSlot < 0) vr.ShowWristButton(device, relative, width, bobSlot, wristLayout, pressed, buttonBob);
        vr.ShowWristHighlight(device, relative, width, hover, wristLayout, buttonBob);
        // With "Outline always visible" on, the selected frames (ring and glow) are their own overlays: they follow the hide-at-angle fade only, the lit face and label stay in the panel.
        // Same mode, pattern and toggles as the panel above: the panel leaves the frame of exactly these slots out (WristMenu.CoveredSlots).
        int outlined = wristOutlineAlways ? WristMenu.SelectedSlots(wristOutlineSlots, shownMode, wristLayout, ActivePatternKey, toggles) : 0;
        vr.ShowWristOutlines(device, relative, width, wristOutlineSlots, outlined, wristLayout, MathF.Round(wristFade * 100) / 100, buttonBob);
        vr.ShowWristGrabOutline(device, wristGrabOffset is not null ? relative : null, width, wristLayout.UploadSize);
        vr.ShowWristCursor(device, cursor is Vector2 uv ? WristMenu.CursorPose(relative, width, WristMenu.HeightFor(width, wristLayout), uv) : null, WristMenu.WidthFor(wristMenuSizePercent) * .05f);
        UpdateWristInfoBar(vr, device, relative, width, accentShown);
    }

    /// <summary>A click on a wrist menu slot: starts the press bob and runs the entry.</summary>
    private void ClickWristSlot(int slot)
    {
        wristBob.Press(slot);
        ActivateWristEntry(wristLayout.Entries[slot]);
    }

    /// <summary>The hovered item, or -1 when it is a greyed-out button (no highlight, no click). Idle Bobbing is only greyed while Swing is on.</summary>
    internal int WristHoverable(int slot, WristToggleState toggles) =>
        slot >= 0 && slot < wristLayout.Entries.Count && wristLayout.Entries[slot] is var entry
            && (entry.Toggle != WristToggle.IdleBobbing || swingMode) && toggles.IsUnavailable(entry) ? -1 : slot;

    /// <summary>
    /// The mode the wrist menu outlines: none while a gimmick is on (it replaces the selected mode), Space Drag while a gimmick's page stands in for it
    /// (Keep Space Drag active: input is Space Drag's there, whatever mode is selected), else the selected mode.
    /// </summary>
    internal TeleportMode? WristShownMode => IsGimmickOn ? null : PageDragNow ? TeleportMode.SpaceDrag : mode;

    /// <summary>
    /// What a wrist toggle shows: the value of the mode that works now (<see cref="WristShownMode"/>), or on when any mode has it on if this mode lacks the option
    /// (floor and ceiling bounce: the two drag modes). Idle bobbing is one global switch. Walls shows while placing them.
    /// </summary>
    internal bool WristToggleOn(WristToggle toggle)
    {
        if (Gimmicks.For(toggle) is { } gimmick) return gimmick.IsOn(this);
        bool? own = toggle switch
        {
            WristToggle.IdleBobbing => idleBobbing,
            WristToggle.FloorBounce => (WristShownMode ?? mode) switch { TeleportMode.SpaceDrag => spaceDragFloorBounce, TeleportMode.SpaceDrag3D => floorBounce, _ => null },
            WristToggle.CeilingBounce => (WristShownMode ?? mode) switch { TeleportMode.SpaceDrag => spaceDragCeilingBounce, TeleportMode.SpaceDrag3D => ceilingBounce, _ => null },
            WristToggle.Walls => PlacingAnyWalls || walls.Count > 0,
            WristToggle.ResetOffset => resetOffsetSlot != 0, // lit while a slot is picked (the default arm below would light it with Show boundaries)
            WristToggle.NextWall or WristToggle.Upright or WristToggle.SmoothReset or WristToggle.RollForward45 or WristToggle.RollBack45 or WristToggle.RollForward90 or WristToggle.RollBack90 => false, // buttons: never "on"
            _ => showDragGrids
        };
        return own ?? toggle switch
        {
            WristToggle.FloorBounce => spaceDragFloorBounce || floorBounce,
            _ => spaceDragCeilingBounce || ceilingBounce
        };
    }

    /// <summary>The toggle states for the wrist panel; nothing (so nothing to redraw) while the menu has no toggle item.</summary>
    internal WristToggleState WristToggles()
    {
        bool modesOff = !Gimmicks.IsModeUsable(FreezeSwitchedOn);
        if (!wristLayout.HasToggles) return new(0, null, ModesUnavailable: modesOff);
        int on = 0, unavailable = 0;
        bool gimmick = IsGimmickOn, flipOn = ResetOffsetFlipOn, bandOn = SmoothResetBandOk;
        bool wallsMode = WristShownMode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D;
        foreach (var (toggle, _, _) in WristMenu.Toggles)
        {
            if (WristToggleOn(toggle)) on |= WristToggleState.Bit(toggle);
            // A gimmick that is on ignores every other toggle: they are shown unavailable and do nothing. "Next wall" works only while Spiderman mode is on
            // (with no gimmick on that only matters when it is on the menu, so the mask stays empty otherwise).
            if (!Gimmicks.IsUsable(toggle, gimmick, spidermanMode, wallsMode, PlacingAnyWalls, DashboardPanel.IsTeleportCategory(mode), flipOn, bandOn, swingMode, FreezeSwitchedOn) && (gimmick || wristLayout.Entries.Any(entry => entry.Toggle == toggle))) unavailable |= WristToggleState.Bit(toggle);
        }
        // "Remove walls" (edit blocked) only shows where the button works; a greyed button shows what it would do in a mode without walls.
        bool editBlocked = GimmickSettling && Gimmicks.IsUsable(WristToggle.Walls, gimmick, spidermanMode, wallsMode, PlacingAnyWalls);
        return new(on, DashboardPanel.WallButtonText(PlacingAnyWalls, walls.Count, EditingWalls, editBlocked), unavailable, ResetOffsetLabel, modesOff);
    }

    // Cached so the panel state compares equal between ticks (a fresh array made it re-render 100x per second).
    private (string Key, string Name)[] WristPatternList = [];

    /// <summary>The saved pattern that is selected in Custom Patterns, if any.</summary>
    private string? ActivePatternKey => mode == TeleportMode.Custom && selectedPattern >= 0 && selectedPattern < patternKeys.Length ? patternKeys[selectedPattern] : null;

    private bool WristEditorOpen => settingsOpen && wristSettingsOpen && wristLayoutOpen;
    private bool PointEditorOpen => editPoint >= 0 && mode == TeleportMode.Custom && !settingsOpen && !infoOpen && !GimmicksViewOpen && activePattern is not null;
    private int WristItemCount => Math.Min(wristPaletteCount, DashboardPanel.WristMaxItems);
    private DashboardPanel.WristEditorGeometry WristEditorPlaces => DashboardPanel.WristEditorGeometryFor(wristColumns, wristRows);
    private int WristScrollMax => WristEditorPlaces.ScrollMax(WristItemCount);
    private int PointScrollMax => DashboardPanel.PointScrollMax(activePattern?.Points.Length ?? 0);
    private bool InfoScrollOpen => infoOpen;
    private int InfoScrollMax => DashboardPanel.InfoScrollMax(infoTopic);

    private PointF? PanelPointer(bool inVr) => inVr ? vrPointer is Point v ? v : null
        : desktopPointer is Point mouse ? DesktopPanelPoint(mouse) : null;

    /// <summary>Per-frame scroll and picture glide animation; a point cell being typed into is committed as soon as the table moves under it.</summary>
    private void AdvanceScrolls()
    {
        if (WristEditorOpen) wristScroll.Advance(WristScrollMax);
        if (WristEditorOpen) wristGlide.Advance();
        else wristGlide.Stop(); // leaving the page drops a running glide
        // Another topic (picked, moved, deleted or newly saved text) starts at the top.
        if (infoTopic != infoScrollTopic || !infoOpen)
        {
            infoScroll.To(0, 0, false);
            infoScrollTopic = infoOpen ? infoTopic : -1;
        }
        if (InfoScrollOpen) infoScroll.Advance(InfoScrollMax);
        if (!PointEditorOpen) return;
        pointScroll.Advance(PointScrollMax);
        if (editingCell.HasValue && MathF.Abs(pointScroll.Offset - pointOffsetSeen) > .5f)
            FinishPointInput(pointInput.Visible ? pointInput.Text : null);
        pointOffsetSeen = pointScroll.Offset;
    }

    /// <summary>
    /// Pointer press or release for a scrolling list. Returns true when the event is used up: a press or release on the
    /// scrollbar, or the release that ends a thumb or list drag (which must not click whatever is under the pointer).
    /// </summary>
    private bool HandleScrollPointer(SmoothScroll scroll, bool open, DashboardAction trackAction, Rectangle list, Rectangle track, int max,
        Func<Rectangle> thumb, DashboardAction action, bool down, bool inVr)
    {
        if (!down) return scroll.Release(inVr) || (open && action == trackAction);
        if (!open || PanelPointer(inVr) is not PointF at) return false;
        if (action == trackAction)
        {
            scroll.PressThumb(inVr, at.Y, thumb(), track, max);
            return true;
        }
        if (list.Contains(Point.Truncate(at))) scroll.PressList(inVr, at.Y);
        return false;
    }

    /// <summary>Pointer moved (desktop mouse or VR pointer): drags whichever scrollbar thumb or list is held.</summary>
    private void MoveScrollers(bool inVr, float y)
    {
        if (WristEditorOpen)
            wristScroll.Move(inVr, y, WristEditorPlaces.ScrollTrack, WristEditorPlaces.ScrollThumb(wristScroll.Pixels, WristItemCount).Height, WristScrollMax);
        if (InfoScrollOpen)
            infoScroll.Move(inVr, y, DashboardPanel.InfoScrollTrack, DashboardPanel.InfoScrollThumb(infoScroll.Pixels, infoTopic).Height, InfoScrollMax);
        if (PointEditorOpen)
            pointScroll.Move(inVr, y, DashboardPanel.PointScrollTrack, DashboardPanel.PointScrollThumb(pointScroll.Pixels, activePattern!.Points.Length).Height, PointScrollMax);
    }

    private void RebuildWristLayout()
    {
        wristLayout = WristLayout.Create(wristSlots, wristColumns, wristRows, WristPatternList);
        wristPaletteCount = WristLayout.Palette(wristSlots, WristPatternList).Count;
    }

    /// <summary>The grid cells with unknown (deleted pattern) and repeated keys cleared: what the editor works on.</summary>
    private string?[] WristEditorSlots() => WristLayout.Normalize(wristSlots, wristColumns, wristRows, WristPatternList);

    private void SetWristSlots(string?[] slots)
    {
        wristSlots = slots;
        RebuildWristLayout();
        saveSettingsAt = AppClock.Ms + 250;
    }

    /// <summary>
    /// Press or release in the wrist menu editor. A press on a listed item or a placed button picks it up; the release drops it:
    /// on a grid cell it lands there (swapping with, or replacing, what was there), anywhere else it comes off the menu. A press
    /// released without moving is a tap: a listed item goes to the first free cell, a placed button stays. Returns true when used up.
    /// </summary>
    private bool HandleWristDrag(DashboardAction action, bool down, bool inVr)
    {
        if (!WristEditorOpen)
        {
            wristDrag = null;
            return false;
        }
        if (down)
        {
            if (PanelPointer(inVr) is not PointF at) return false;
            int from = -1;
            string? key = null;
            if (action >= DashboardAction.WristPaletteItem && action < DashboardAction.WristPaletteItem + DashboardPanel.WristMaxItems)
            {
                var palette = WristLayout.Palette(WristEditorSlots(), WristPatternList);
                int index = action - DashboardAction.WristPaletteItem;
                if (index < palette.Count) key = palette[index].Key;
            }
            else if (action >= DashboardAction.WristGridCell && action < DashboardAction.WristGridCell + WristLayout.MaxItems)
            {
                from = action - DashboardAction.WristGridCell;
                var slots = WristEditorSlots();
                key = from < slots.Length ? slots[from] : null;
            }
            if (key is null) return false;
            wristDragStart = Point.Truncate(at);
            wristDragInVr = inVr;
            wristDrag = new WristDragState(key, from, wristDragStart, false);
            return true;
        }
        if (wristDrag is not { } drag || wristDragInVr != inVr) return false;
        wristDrag = null;
        var current = WristEditorSlots();
        if (!drag.Active)
        {
            int free = WristLayout.FirstEmptyCell(current);
            if (drag.From < 0 && free >= 0) SetWristSlots(WristLayout.Drop(current, wristColumns, drag.Key, -1, free, false));
        }
        else if (PanelPointer(inVr) is PointF at)
        {
            // Dropped on the line between two cells: the button spans both.
            var target = DashboardPanel.WristDropAt(at, State);
            SetWristSlots(WristLayout.Drop(current, wristColumns, drag.Key, drag.From, target.Cell, target.Wide));
        }
        return true;
    }

    /// <summary>Pointer moved (desktop mouse or VR pointer): the dragged item follows it once it left the press point by more than a few pixels.</summary>
    private void MoveWristDrag(bool inVr)
    {
        if (wristDrag is not { } drag || wristDragInVr != inVr || PanelPointer(inVr) is not PointF at) return;
        var pointer = Point.Truncate(at);
        bool active = drag.Active || Math.Max(Math.Abs(pointer.X - wristDragStart.X), Math.Abs(pointer.Y - wristDragStart.Y)) > SmoothScroll.DragThreshold;
        wristDrag = drag with { Pointer = pointer, Active = active };
    }

    /// <summary>Drops a drag held by one pointer kind without changing anything (mouse capture lost, VR dashboard closed).</summary>
    private void CancelWristDrag(bool inVr)
    {
        if (wristDrag is not null && wristDragInVr == inVr) wristDrag = null;
    }

    /// <summary>A wrist menu click: a mode switches to it, a toggle flips its option in every mode that has it; a saved pattern opens exactly as choosing it in the Custom tab.</summary>
    private void ActivateWristEntry(WristEntry entry)
    {
        // While Freeze is on, the greyed-out mode buttons and other gimmicks' buttons do nothing (HandleAction would switch to them).
        if (FreezeSwitchedOn && WristToggles().IsUnavailable(entry)) return;
        if (entry.Toggle is WristToggle toggle)
        {
            // The greyed-out walls button (a mode without walls) does nothing.
            if (toggle == WristToggle.Walls && WristToggles().IsUnavailable(toggle)) return;
            // A gimmick's button turns it on or off (the only way to); the other toggles are unavailable while a gimmick is on (HandleAction ignores them).
            HandleAction(Gimmicks.For(toggle) is { } gimmick ? DashboardAction.GimmickToggle + Gimmicks.IndexOf(gimmick) : toggle switch
            {
                WristToggle.IdleBobbing => DashboardAction.WristBobbingAll,
                WristToggle.FloorBounce => DashboardAction.WristFloorBounceAll,
                WristToggle.CeilingBounce => DashboardAction.WristCeilingBounceAll,
                WristToggle.Walls => DashboardAction.DragWalls,
                WristToggle.NextWall => DashboardAction.SpidermanNextWall,
                WristToggle.Upright => DashboardAction.WristUpright,
                WristToggle.SmoothReset => DashboardAction.WristSmoothReset,
                WristToggle.ResetOffset => DashboardAction.WristResetOffset,
                WristToggle.RollForward45 => DashboardAction.WristRollForward45,
                WristToggle.RollBack45 => DashboardAction.WristRollBack45,
                WristToggle.RollForward90 => DashboardAction.WristRollForward90,
                WristToggle.RollBack90 => DashboardAction.WristRollBack90,
                _ => DashboardAction.ShowDragGrids
            });
            RefreshPanel();
            return;
        }
        if (!entry.IsPattern)
        {
            HandleAction(WristMenu.ActionFor(entry.Mode));
            return;
        }
        int index = Array.FindIndex(patternKeys, key => string.Equals(key, entry.Pattern, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;
        var before = CurrentSettings;
        OpenPattern(index);
        // Not through HandleAction, so the save the dashboard path schedules is scheduled here (the mode may have changed).
        if (settingsFile is not null && before != CurrentSettings)
            saveSettingsAt = AppClock.Ms + 250;
        RefreshPanel();
    }

    /// <summary>A pattern was renamed (its file name changed) or deleted: keep or drop its wrist menu entry.</summary>
    private void RemapWristPattern(string? oldKey, string? newKey)
    {
        if (oldKey is null || string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase)) return;
        // A renamed pattern keeps its cell under the new file name; a deleted one leaves it empty.
        string? renamed = newKey is null ? null : WristEntry.PatternKey(newKey);
        wristSlots = [.. wristSlots.Select(key => string.Equals(key, WristEntry.PatternKey(oldKey), StringComparison.OrdinalIgnoreCase) ? renamed : key)];
    }
}
