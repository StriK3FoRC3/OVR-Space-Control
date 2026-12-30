// The gimmick registry and the runtime override layer. A gimmick is a special mode of its own that is only turned on and off on the wrist menu.
// Idle Bobbing is not one of them (it can be on with any gimmick): see Gimmicks.Pages.
// Add one: a WristToggle value, an entry in Gimmicks.All (the Gimmicks list, the wrist menu editor and the wrist button all read it) and its page drawing/hit test.
// All holds six: Australian, Spiderman, Rubber Band, Direct Walk, Freeze, Swing. With Idle Bobbing, Smooth Reset, Reset Offset and Snap Roll the list is exactly full (DashboardPanel.MaxGimmicks = 10).
using System.Numerics;

/// <summary>
/// One gimmick. <see cref="Toggle"/> is its wrist key (saved layouts store it, so never rename it), <see cref="Name"/> the entry in the Gimmicks list,
/// <see cref="WristLabel"/> the wrist button. <see cref="Draw"/> and <see cref="Hit"/> are its settings page (below the shared heading and hint).
/// While it is on the selected mode is <see cref="StandInMode"/> and every other movement feature is ignored (see MainWindow.IsGimmickOn).
/// </summary>
internal sealed record Gimmick(string Name, WristToggle Toggle, string WristLabel, string Description, TeleportMode StandInMode, string OnText, string OffText,
    Func<MainWindow, bool> IsOn, Func<MainWindow, string?> CannotStart, Action<MainWindow> Start, Action<MainWindow> Stop,
    Func<Point, PanelState, (DashboardAction Action, Rectangle Bounds)> Hit, Action<Graphics, PanelState> Draw, string? HintOverride = null)
{
    /// <summary>Where a gimmick is switched on and off, as the Gimmicks page says it.</summary>
    public string WristHint => HintOverride ?? $"Turn it on or off with the {WristLabel} button on the wrist menu. Add it in Settings > Wrist menu settings > Customize > Edit layout.";
}

internal static class Gimmicks
{
    public static readonly Gimmick[] All =
    [
        new("Australian Mode", WristToggle.Australian, "Australian",
            "Flips you upside down around your headset, then gravity pulls you to the ceiling. Uses plain Space Drag, or your Space Drag settings if Keep active is on.",
            TeleportMode.SpaceDrag, "Australian mode on. You are standing on the ceiling.", "Australian mode off.",
            window => window.AustralianSwitchedOn, window => window.AustralianCannotStart, window => window.StartAustralian(), window => window.StopAustralian(),
            DashboardPanel.HitAustralianPage, DashboardPanel.DrawAustralianPage),
        new("Spiderman Mode", WristToggle.Spiderman, "Spiderman",
            "Starts you on the floor, no walls needed. Touch a wall or the ceiling, or press Next wall, to turn around your headset and stand on it. Uses plain Space Drag, or your Space Drag settings if Keep active is on.",
            TeleportMode.SpaceDrag, "Spiderman mode on. Walk to a wall or press Next wall.", "Spiderman mode off.",
            window => window.SpidermanSwitchedOn, window => window.SpidermanCannotStart, window => window.StartSpiderman(), window => window.StopSpiderman(),
            DashboardPanel.HitSpidermanPage, DashboardPanel.DrawSpidermanPage),
        new("Rubber Band", WristToggle.RubberBand, "Rubber band",
            "Anchors you where you are. Drag away with Action, let go and the band pulls you back.",
            TeleportMode.SpaceDrag, "Rubber Band on. You are anchored here.", "Rubber Band off.",
            window => window.RubberBandSwitchedOn, window => window.RubberBandCannotStart, window => window.StartRubberBand(), window => window.StopRubberBand(),
            DashboardPanel.HitRubberBandPage, DashboardPanel.DrawRubberBandPage,
            "Turn it on or off with the Rubber band button on the wrist menu. Add it in Edit layout."), // shortened: the default path wording ends its first line too far right and is cut off
        new("Direct Walk", WristToggle.DirectWalk, "Direct walk",
            "Walk with the left stick and turn with the right stick. Moves your play space, so it works in every game. The Action button does nothing while it's on.",
            TeleportMode.SpaceDrag, "Direct Walk on. Left stick walks, right stick turns.", "Direct Walk off.",
            window => window.DirectWalkSwitchedOn, window => null, window => window.StartDirectWalk(), window => window.StopDirectWalk(),
            DashboardPanel.HitDirectWalkPage, DashboardPanel.DrawDirectWalkPage),
        new("Freeze", WristToggle.Freeze, "Freeze",
            "Keeps your headset at the same spot in the play space. Walking in your room no longer moves you.",
            TeleportMode.SpaceDrag, "Freeze on. Walking in your room no longer moves you.", "Freeze off.",
            window => window.FreezeSwitchedOn, window => window.FreezeCannotStart, window => window.StartFreeze(), window => window.StopFreeze(),
            DashboardPanel.HitFreezePage, DashboardPanel.DrawFreezePage),
        new("Swing", WristToggle.Swing, "Swing",
            "Hangs you from a point above your head, like a swing. Boost (or a kick, with Kick to push) pushes you and holding Reset brakes.",
            TeleportMode.SpaceDrag, "Swing on. Press Boost to push.", "Swing off.",
            window => window.SwingSwitchedOn, window => window.SwingCannotStart, window => window.StartSwing(), window => window.StopSwing(),
            DashboardPanel.HitSwingPage, DashboardPanel.DrawSwingPage)
    ];

    /// <summary>
    /// The Gimmicks list: every gimmick of <see cref="All"/> plus four non-exclusive pages, Idle Bobbing, Smooth Reset, Reset Offset and Snap Roll. None is in
    /// <see cref="All"/>, so nothing that loops over the gimmicks (ActiveGimmick, SetGimmick, the wrist catalog) sees them, and Idle Bobbing can be on with any gimmick.
    /// Their entries here are only the page (name, description, drawing, hit test); Idle Bobbing's on/off switch is the wrist toggle and the page's own button, Smooth Reset has
    /// no on/off (its wrist button starts a flight), Reset Offset has none either (its wrist button picks a saved height), Snap Roll has none either (its four wrist Roll buttons work in every mode).
    /// </summary>
    public static readonly Gimmick[] Pages =
    [
        .. All,
        new("Idle Bobbing", WristToggle.IdleBobbing, "Idle bobbing",
            "Makes you hover gently up and down while you hold still. Works in every mode and with every gimmick but Swing. Bobbing time is how long one up and down takes.",
            TeleportMode.SpaceDrag, "Idle bobbing on.", "Idle bobbing off.",
            window => window.BobbingNow, window => null, window => { }, window => { },
            DashboardPanel.HitBobbingPage, DashboardPanel.DrawBobbingPage,
            "Turn it on or off here or with the Idle bobbing button on the wrist menu."),
        new("Smooth Reset", WristToggle.SmoothReset, "Smooth reset",
            "Flies you back to where you started, like a plane coming in to land: a slow start, a steady flight and a soft touchdown. It turns you back around on the way. It works in Space Drag, 3D Space Drag, Flight Mode and with Rubber Band on, not in the teleport modes.",
            TeleportMode.SpaceDrag, "", "", window => false, window => null, window => { }, window => { },
            DashboardPanel.HitSmoothResetPage, DashboardPanel.DrawSmoothResetPage,
            "Start it with the Smooth reset button on the wrist menu (add it in Settings > Wrist menu settings > Customize > Edit layout), or turn on Override Reset button."),
        new("Reset Offset", WristToggle.ResetOffset, "Offset",
            "Reset and Smooth Reset bring you to a set height instead of the floor. The wrist Offset button picks which one. 0 = off, below 0 = under the floor.",
            TeleportMode.SpaceDrag, "", "", window => false, window => null, window => { }, window => { },
            DashboardPanel.HitResetOffsetPage, DashboardPanel.DrawResetOffsetPage,
            "Pick an offset with the Offset button on the wrist menu (add it in Settings > Wrist menu settings > Customize > Edit layout)."),
        new("Snap Roll", WristToggle.RollForward90, "Roll",
            "Rotates you around your headset, a controller or a tracker: 45° or 90° per press of a wrist + / − button. Works in every mode, and presses add up. Reset or the wrist Upright button puts you level again.",
            TeleportMode.SpaceDrag, "", "", window => false, window => null, window => { }, window => { },
            DashboardPanel.HitSnapRollPage, DashboardPanel.DrawSnapRollPage,
            "Add the +45°, −45°, +90° and −90° buttons in Settings > Wrist menu settings > Customize > Edit layout.")
    ];

    /// <summary>The index of the Idle Bobbing page in <see cref="Pages"/> (right after the gimmicks).</summary>
    public static int BobbingPage => All.Length;

    /// <summary>The index of the Smooth Reset page in <see cref="Pages"/> (the page after Idle Bobbing).</summary>
    public static int SmoothResetPage => All.Length + 1;

    /// <summary>The index of the Reset Offset page in <see cref="Pages"/> (after Smooth Reset, before Snap Roll).</summary>
    public static int ResetOffsetPage => All.Length + 2;

    /// <summary>The index of the Snap Roll page in <see cref="Pages"/> (the last one).</summary>
    public static int SnapRollPage => All.Length + 3;

    /// <summary>The gimmick behind a wrist toggle, or null for the ordinary toggles.</summary>
    public static Gimmick? For(WristToggle toggle) => Array.Find(All, gimmick => gimmick.Toggle == toggle);

    public static int IndexOf(Gimmick gimmick) => Array.IndexOf(All, gimmick);

    /// <summary>The index of Direct Walk's page (it, like the Idle Bobbing page, leaves input to the selected mode while its gimmick is off: it has no Space Drag of its own to show).</summary>
    public static int DirectWalkPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.DirectWalk);

    /// <summary>The index of Rubber Band's page (it has no Space Drag surfaces of its own either: the band is anchored where you are, the selected mode's boundaries stay).</summary>
    public static int RubberBandPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.RubberBand);

    /// <summary>The indexes of Freeze's and Swing's pages (like Direct Walk's and Rubber Band's they have no Space Drag surfaces of their own).</summary>
    public static int FreezePage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Freeze);
    public static int SwingPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Swing);

    public static int AustralianPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Australian);
    public static int SpidermanPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Spiderman);

    /// <summary>The four wrist Roll buttons of Snap Roll (never on, not gimmicks).</summary>
    public static bool IsRollToggle(WristToggle toggle) => toggle is WristToggle.RollForward45 or WristToggle.RollBack45 or WristToggle.RollForward90 or WristToggle.RollBack90;

    /// <summary>The wrist toggles that are gimmicks (the ones that stay usable while a gimmick is on).</summary>
    public static bool IsGimmickToggle(WristToggle toggle) => For(toggle) is not null;

    /// <summary>
    /// Whether a wrist toggle works right now: with no gimmick on every toggle but "Next wall" (a part of Spiderman mode, not a gimmick) does; with one on only the
    /// gimmicks' own buttons, "Show boundaries" (it draws the gimmick's surfaces) and "Idle bobbing" (global, works with every gimmick) do, plus "Next wall" while Spiderman mode is on.
    /// The walls button is for modes where walls have an effect: with no gimmick on it needs a mode that uses walls (<paramref name="wallsMode"/>: Space Drag, 3D Space Drag), with a gimmick on
    /// only Spiderman mode (it walks on them and places them). Walls do nothing in Australian mode and Direct Walk, so there it is unavailable. While walls are being placed
    /// (<paramref name="placing"/>) it always works: a placement can be cancelled. The Smooth reset button works with no gimmick on and not in a teleport mode (<paramref name="teleportMode"/>).
    /// The four Roll buttons work in every mode, with no gimmick on. The Offset button works in every mode and with every gimmick but the flip ones (<paramref name="flipOn"/>: Australian or Spiderman mode on, active or settling).
    /// Smooth reset also works while Rubber Band runs (<paramref name="bandOn"/>: the gimmick is on, no flip gimmick turns back, the driver carries the band): the only gimmick it works with.
    /// With Swing on (<paramref name="swingOn"/>) "Show boundaries", "Idle bobbing" and the Offset button do not work either.
    /// With Freeze on (<paramref name="freezeOn"/>) the other gimmicks' buttons do not work: turn Freeze off first. The mode buttons follow <see cref="IsModeUsable"/>.
    /// </summary>
    public static bool IsUsable(WristToggle toggle, bool gimmickOn, bool spidermanOn, bool wallsMode = true, bool placing = false, bool teleportMode = false, bool flipOn = false, bool bandOn = false, bool swingOn = false, bool freezeOn = false) =>
        freezeOn && toggle != WristToggle.Freeze && IsGimmickToggle(toggle) ? false :
        swingOn && toggle is WristToggle.Boundaries or WristToggle.IdleBobbing or WristToggle.ResetOffset ? false :
        IsRollToggle(toggle) ? !gimmickOn :
        toggle == WristToggle.ResetOffset ? !flipOn :
        toggle == WristToggle.Walls ? placing || (gimmickOn ? spidermanOn : wallsMode) :
        toggle == WristToggle.SmoothReset ? (!gimmickOn || bandOn) && !teleportMode :
        toggle == WristToggle.NextWall ? spidermanOn : toggle is WristToggle.Boundaries or WristToggle.IdleBobbing || !gimmickOn || IsGimmickToggle(toggle);

    /// <summary>Whether the wrist menu's mode buttons (the modes and the saved patterns) work right now: not while Freeze is on.</summary>
    public static bool IsModeUsable(bool freezeOn) => !freezeOn;
}

internal sealed partial class MainWindow
{
    /// <summary>Values the movement code uses while a gimmick is on: a fresh install's, whatever the user saved.</summary>
    private static readonly AppSettings Fresh = AppSettings.FreshDefaults;

    private TeleportMode? gimmickPreviousMode;
    /// <summary>The open Custom pattern and its selection from before the first gimmick (ApplyMode clears them), put back when it goes off.</summary>
    private (SavedPattern? Pattern, int Selected)? gimmickPreviousPattern;

    internal bool AustralianSwitchedOn => australianMode;
    internal string? AustralianCannotStart => driverReadyForTests ?? (rotationDriver.Ready && rotationDriver.SupportsFlip)
        ? null : "Australian mode needs the SteamVR driver (install it in Settings, then restart SteamVR).";

    internal void StartAustralian()
    {
        australianMode = true;
        australianNoticeShown = false;
    }

    internal void StopAustralian()
    {
        australianMode = false;
        australianNoticeShown = false;
    }

    /// <summary>The gimmick that is on, or null. Only one can be on.</summary>
    internal Gimmick? ActiveGimmick
    {
        get
        {
            foreach (var gimmick in Gimmicks.All)
                if (gimmick.IsOn(this)) return gimmick;
            return null;
        }
    }

    /// <summary>A gimmick is on: every other movement feature and its settings are ignored. The saved fields are never touched; the movement code reads the *Now values below.</summary>
    internal bool IsGimmickOn => ActiveGimmick is not null;

    /// <summary>The Gimmicks page is what the panel shows: its tab was opened, or a gimmick is on (Space Drag's own settings do not apply then).</summary>
    private bool GimmicksViewOpen => gimmicksOpen || IsGimmickOn;

    /// <summary>
    /// A gimmick other than Rubber Band is on and the saved "Keep Space Drag active" is on: the gimmick then uses the user's Space Drag tab settings (drag feel, strength, brake, resistance,
    /// floor bounce, height lock, rotate), all along the user's own up (see <see cref="UpAxis"/>). Off, plain Space Drag with a fresh install's values.
    /// Rubber Band never uses the Space Drag tab's values (its own settings do the work), so it always counts as plain Space Drag here.
    /// </summary>
    internal bool GimmickUsesDragTab => IsGimmickOn && keepSpaceDragActive && !rubberBandMode;
    private bool FreshDragNow => IsGimmickOn && (!keepSpaceDragActive || rubberBandMode);

    internal DragControls DragNow => FreshDragNow ? DragControls.Default : dragSettings;
    internal int BrakeNow => FreshDragNow ? Fresh.SpaceDragBrakeStrength ?? AppSettings.DefaultBrakeStrength : BrakeStrengthForMode;
    internal int SpaceDragResistanceNow => FreshDragNow ? Fresh.SpaceDragResistance : spaceDragResistance;
    /// <summary>Idle bobbing is global: it does not depend on the mode or on a gimmick (nor on Keep Space Drag active). Only Swing stops it.</summary>
    internal bool BobbingNow => idleBobbing && !swingMode;
    internal int SpaceDragGravityNow => FreshDragNow ? Fresh.SpaceDragGravity : spaceDragGravity;
    internal bool SpaceDragLockHeightNow => FreshDragNow ? Fresh.SpaceDragLockHeight : spaceDragLockHeight;
    internal bool SpaceDragRotateNow => FreshDragNow ? Fresh.SpaceDragRotate : spaceDragRotate;
    internal bool SpaceDragFloorBounceNow => FreshDragNow ? Fresh.SpaceDragFloorBounce : spaceDragFloorBounce;
    /// <summary>The ceiling and Space Drag's walls stay off while a gimmick is on: they would sit on the wrong axis.</summary>
    internal bool SpaceDragCeilingBounceNow => !IsGimmickOn && spaceDragCeilingBounce;
    internal bool KeepSpaceDragActiveNow => IsGimmickOn ? Fresh.KeepSpaceDragActive : keepSpaceDragActive;
    /// <summary>
    /// Spiderman mode is on and started: placing walls works then, in standing coordinates (the poses the app reads are already turned by the driver's flip, so the laser
    /// meets the floor plane Y = 0 as the apps see it, on the floor with a held yaw and on the ceiling after the roll).
    /// </summary>
    internal bool SpidermanPlacingOk => spidermanMode && spiderman.Active && !spidermanReturning && !australianReturning;
    /// <summary>Placing waits while another gimmick is on or the space is still turning back (the poses are turned then).</summary>
    private bool GimmickSettling => !SpidermanPlacingOk && (IsGimmickOn || australian.Active || spiderman.Active || australianReturning || spidermanReturning);
    /// <summary>Either wall button started placing (they share one list).</summary>
    private bool PlacingAnyWalls => placingWalls || placingSpidermanWalls;
    internal bool PlacingWallsNow => placingWalls && !GimmickSettling;
    internal bool PlacingSpidermanWallsNow => placingSpidermanWalls && !GimmickSettling;
    /// <summary>The Gimmicks page is what the panel shows (Settings and Info are other views).</summary>
    internal bool OnGimmickPage => GimmicksViewOpen && !settingsOpen && !infoOpen;
    /// <summary>
    /// The Gimmicks tab shows a gimmick's settings page with that gimmick off and "Keep Space Drag active" on: input works exactly like the Space Drag tab,
    /// whatever mode is selected (the saved mode never changes).
    /// </summary>
    internal bool PageDragNow => gimmicksOpen && !IsGimmickOn && keepSpaceDragActive && !settingsOpen && !infoOpen && HasOwnSurfacePage;
    /// <summary>The picked Gimmicks page belongs to a gimmick that works in Space Drag (Direct Walk's, Rubber Band's, Freeze's, Swing's and the Idle Bobbing page do not: the selected mode keeps working there).</summary>
    private bool HasOwnSurfacePage => gimmickIndex < Gimmicks.All.Length && gimmickIndex != Gimmicks.DirectWalkPage && gimmickIndex != Gimmicks.RubberBandPage &&
        gimmickIndex != Gimmicks.FreezePage && gimmickIndex != Gimmicks.SwingPage;
    /// <summary>The mode the boundaries are drawn for: Space Drag on a gimmick page with Keep active (Flight Mode has none).</summary>
    private TeleportMode GridMode => PageDragNow ? TeleportMode.SpaceDrag : mode;
    /// <summary>
    /// Space Drag's own boundaries (its walls, floor and ceiling) show: no gimmick is on and the Gimmicks page is not what the panel shows (there only that gimmick's own
    /// surfaces show, even with Keep active on). The Idle Bobbing and Direct Walk pages have no surfaces of their own: the selected mode's boundaries show there as usual.
    /// </summary>
    internal bool ShowDragGridsNow => showDragGrids && !IsGimmickOn && !(OnGimmickPage && HasOwnSurfacePage);
    /// <summary>The floor grid shows whenever Show boundaries is on: every mode, every tab (Gimmicks, Settings, Info) and while a gimmick is on.</summary>
    internal bool ShowFloorGridNow => showDragGrids;
    /// <summary>Show boundaries also draws Australian mode's surface (its ceiling plane) while its page is open or it is on, and Spiderman's walls likewise.</summary>
    internal bool ShowAustralianSurfaceNow => showDragGrids && (australianMode || OnGimmickPage && gimmickIndex == Gimmicks.AustralianPage);
    internal bool ShowSpidermanWallsNow => showDragGrids && (spidermanMode || OnGimmickPage && gimmickIndex == Gimmicks.SpidermanPage);
    internal bool WallsBlock => walls.Count > 0 && !IsGimmickOn;

    /// <summary>
    /// Turns a gimmick on or off (the wrist menu is the only way; the Gimmicks page has no button for it). On: any other gimmick goes off first, the
    /// selected mode is remembered (once, from before the first gimmick) and the gimmick's own mode takes over. Off: that mode comes back and, as nothing
    /// saved was changed, every setting and toggle is exactly as it was.
    /// </summary>
    private void SetGimmick(Gimmick gimmick, bool on)
    {
        if (gimmick.IsOn(this) == on) return;
        if (on && gimmick.CannotStart(this) is { } reason)
        {
            ready = status = reason;
            return;
        }
        bool bandRolling = on && gimmick.Toggle == WristToggle.RubberBand && snapRoller.Busy && !snapRoller.Waiting; // before the cancel: Rubber Band's turn upright waits for fresh publishes after a roll that wrote
        if (on) CancelSnapRoll(); // a running Snap Roll ends before anything else writes the driver (the gimmick's level folds what the roll has turned so far)
        EndSpaceTurn();
        // A hold that is still down when Rubber Band ends (it, or another gimmick taking over) is let go into nothing first: CancelAction then must not restore the offset from before the hold (a dead stop).
        if (rubberBandMode && (gimmick.Toggle == WristToggle.RubberBand ? !on : on)) StopRubberBand();
        CancelAction();
        if (on)
        {
            var back = gimmickPreviousMode ?? mode;
            if (gimmickPreviousMode is null) gimmickPreviousPattern = (activePattern, selectedPattern); // ApplyMode below closes the Custom pattern
            foreach (var other in Gimmicks.All)
                if (other != gimmick && other.IsOn(this)) other.Stop(this);
            gimmickPreviousMode = back;
            gimmick.Start(this);
            if (gimmick.Toggle is WristToggle.Australian or WristToggle.Spiderman) resetRaiseApplied = 0; // the flip gimmicks fall to the real floor: a raised floor does not come back after them
            // 3D Space Drag keeps its tilt and lift in the driver: turn it upright and fold it into the play space first (the gimmick's own start waits for it).
            // Rubber Band anchors where you are: a tilted offset (3D drag, Snap Roll ...) is first turned upright about the head, nothing is folded; the band arms when that is over. No tilt: it arms at once.
            if (gimmick.Toggle == WristToggle.RubberBand) BeginBandUpright(bandRolling || SwingHoming); // after a swing the offset is read again once the driver has homed it
            else BeginDriverLevel(gimmick.Toggle switch { WristToggle.Spiderman => spidermanFlipMs, WristToggle.Australian => australianFlipMs, _ => 1000 });
            gimmickIndex = Gimmicks.IndexOf(gimmick);
            // Walls and the boundary grids are ignored now: fade out what is showing (they come back by themselves when it is off).
            long now = AppClock.Ms;
            if (placingWalls || showDragGrids || walls.Count > 0) wallFadeUntil = now;
            placingWalls = false;
            wallEditFlag = false;
            if (placingSpidermanWalls)
            {
                placingSpidermanWalls = false;
                spidermanWallFadeUntil = now;
            }
            if (showDragGrids)
            {
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = now;
            }
            ApplyMode(gimmick.StandInMode);
        }
        else
        {
            var back = gimmickPreviousMode ?? mode;
            gimmickPreviousMode = null;
            CancelDriverLevel();
            gimmick.Stop(this);
            ApplyMode(back);
            if (back == TeleportMode.Custom && gimmickPreviousPattern is { Pattern: not null } kept && mode == back)
            {
                activePattern = kept.Pattern;
                selectedPattern = kept.Selected;
            }
            gimmickPreviousPattern = null;
        }
        ready = status = !on ? gimmick.OffText : gimmick.Toggle == WristToggle.Spiderman && walls.Count == 0 ? SpidermanOnNoWallsText : gimmick.Toggle == WristToggle.Swing && swingKick ? SwingOnKickText : gimmick.OnText;
    }

    internal const string SpidermanOnNoWallsText = "Spiderman mode on. Place walls, then walk to one or press Next wall.";

    /// <summary>Choosing a mode ends the gimmick that stands in for the selected one.</summary>
    private void EndGimmickForModeChoice()
    {
        if (ActiveGimmick is not { } active) return;
        CancelDriverLevel();
        active.Stop(this);
        gimmickPreviousMode = null;
        gimmickPreviousPattern = null;
        ready = status = active.OffText;
    }
}
