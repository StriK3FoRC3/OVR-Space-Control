// The gimmick registry and the runtime override layer. A gimmick is a special mode of its own that is only turned on and off on the wrist menu.
// Idle Bobbing is not one of them (it can be on with any gimmick): see Gimmicks.Pages.
// Add one: a WristToggle value, an entry in Gimmicks.All (the Gimmicks list, the wrist menu editor and the wrist button all read it) and its page drawing/hit test.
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
        new("Direct Walk", WristToggle.DirectWalk, "Direct walk",
            "Walk with the left stick and turn with the right stick. Moves your play space, so it works in every game. The Action button does nothing while it's on.",
            TeleportMode.SpaceDrag, "Direct Walk on. Left stick walks, right stick turns.", "Direct Walk off.",
            window => window.DirectWalkSwitchedOn, window => null, window => window.StartDirectWalk(), window => window.StopDirectWalk(),
            DashboardPanel.HitDirectWalkPage, DashboardPanel.DrawDirectWalkPage)
    ];

    /// <summary>
    /// The Gimmicks list: every gimmick of <see cref="All"/> plus the Idle Bobbing page. Idle Bobbing is a global feature, not an exclusive gimmick: it is not in
    /// <see cref="All"/>, so nothing that loops over the gimmicks (ActiveGimmick, SetGimmick, the wrist catalog) sees it, and it can be on with any gimmick. Its
    /// entries here are only the page (name, description, drawing, hit test); its on/off switch is the wrist toggle and the page's own button.
    /// </summary>
    public static readonly Gimmick[] Pages =
    [
        .. All,
        new("Idle Bobbing", WristToggle.IdleBobbing, "Idle bobbing",
            "Makes you hover gently up and down while you hold still. Works in every mode and with every gimmick. Bobbing time is how long one up and down takes.",
            TeleportMode.SpaceDrag, "Idle bobbing on.", "Idle bobbing off.",
            window => window.BobbingNow, window => null, window => { }, window => { },
            DashboardPanel.HitBobbingPage, DashboardPanel.DrawBobbingPage,
            "Turn it on or off here or with the Idle bobbing button on the wrist menu.")
    ];

    /// <summary>The index of the Idle Bobbing page in <see cref="Pages"/> (right after the gimmicks).</summary>
    public static int BobbingPage => All.Length;

    /// <summary>The gimmick behind a wrist toggle, or null for the ordinary toggles.</summary>
    public static Gimmick? For(WristToggle toggle) => Array.Find(All, gimmick => gimmick.Toggle == toggle);

    public static int IndexOf(Gimmick gimmick) => Array.IndexOf(All, gimmick);

    /// <summary>The index of Direct Walk's page (it, like the Idle Bobbing page, leaves input to the selected mode while its gimmick is off: it has no Space Drag of its own to show).</summary>
    public static int DirectWalkPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.DirectWalk);

    public static int AustralianPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Australian);
    public static int SpidermanPage => Array.FindIndex(All, gimmick => gimmick.Toggle == WristToggle.Spiderman);

    /// <summary>The wrist toggles that are gimmicks (the ones that stay usable while a gimmick is on).</summary>
    public static bool IsGimmickToggle(WristToggle toggle) => For(toggle) is not null;

    /// <summary>
    /// Whether a wrist toggle works right now: with no gimmick on every toggle but "Next wall" (a part of Spiderman mode, not a gimmick) does; with one on only the
    /// gimmicks' own buttons, "Show boundaries" (it draws the gimmick's surfaces) and "Idle bobbing" (global, works with every gimmick) do, plus "Next wall" while Spiderman mode is on.
    /// The walls button is for modes where walls have an effect: with no gimmick on it needs a mode that uses walls (<paramref name="wallsMode"/>: Space Drag, 3D Space Drag), with a gimmick on
    /// only Spiderman mode (it walks on them and places them). Walls do nothing in Australian mode and Direct Walk, so there it is unavailable. While walls are being placed
    /// (<paramref name="placing"/>) it always works: a placement can be cancelled.
    /// </summary>
    public static bool IsUsable(WristToggle toggle, bool gimmickOn, bool spidermanOn, bool wallsMode = true, bool placing = false) =>
        toggle == WristToggle.Walls ? placing || (gimmickOn ? spidermanOn : wallsMode) :
        toggle == WristToggle.NextWall ? spidermanOn : toggle is WristToggle.Boundaries or WristToggle.IdleBobbing || !gimmickOn || IsGimmickToggle(toggle);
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
    /// A gimmick is on and the saved "Keep Space Drag active" is on: the gimmick then uses the user's Space Drag tab settings (drag feel, strength, brake, resistance,
    /// floor bounce, height lock, rotate), all along the user's own up (see <see cref="UpAxis"/>). Off, plain Space Drag with a fresh install's values.
    /// </summary>
    internal bool GimmickUsesDragTab => IsGimmickOn && keepSpaceDragActive;
    private bool FreshDragNow => IsGimmickOn && !keepSpaceDragActive;

    internal DragControls DragNow => FreshDragNow ? DragControls.Default : dragSettings;
    internal int BrakeNow => FreshDragNow ? Fresh.SpaceDragBrakeStrength ?? AppSettings.DefaultBrakeStrength : BrakeStrengthForMode;
    internal int SpaceDragResistanceNow => FreshDragNow ? Fresh.SpaceDragResistance : spaceDragResistance;
    /// <summary>Idle bobbing is global: it does not depend on the mode or on a gimmick (nor on Keep Space Drag active).</summary>
    internal bool BobbingNow => idleBobbing;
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
    /// <summary>The picked Gimmicks page belongs to a gimmick that works in Space Drag (Direct Walk's and the Idle Bobbing page do not: the selected mode keeps working there).</summary>
    private bool HasOwnSurfacePage => gimmickIndex < Gimmicks.All.Length && gimmickIndex != Gimmicks.DirectWalkPage;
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
        EndSpaceTurn();
        CancelAction();
        if (on)
        {
            var back = gimmickPreviousMode ?? mode;
            if (gimmickPreviousMode is null) gimmickPreviousPattern = (activePattern, selectedPattern); // ApplyMode below closes the Custom pattern
            foreach (var other in Gimmicks.All)
                if (other != gimmick && other.IsOn(this)) other.Stop(this);
            gimmickPreviousMode = back;
            gimmick.Start(this);
            // 3D Space Drag keeps its tilt and lift in the driver: turn it upright and fold it into the play space first (the gimmick's own start waits for it).
            BeginDriverLevel(gimmick.Toggle switch { WristToggle.Spiderman => spidermanFlipMs, WristToggle.Australian => australianFlipMs, _ => 1000 });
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
        ready = status = !on ? gimmick.OffText : gimmick.Toggle == WristToggle.Spiderman && walls.Count == 0 ? SpidermanOnNoWallsText : gimmick.OnText;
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
