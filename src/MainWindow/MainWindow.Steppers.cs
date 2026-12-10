// Main window: ResetStepper (triple-press reset), stepper list, hold repeat and its timing.

internal sealed partial class MainWindow
{
    /// <summary>
    /// Triple press on a stepper's value: sets what that stepper shows right now back to the value a fresh install has
    /// (<see cref="AppSettings.FreshDefaults"/>, <see cref="CircleControls.Default"/> and the other defaults), with the same side effects as a step.
    /// <paramref name="stepper"/> is the stepper's "-" action, as <see cref="DashboardPanel.StepperValueAt"/> returns it.
    /// </summary>
    internal void ResetStepper(DashboardAction stepper)
    {
        var fresh = AppSettings.FreshDefaults;
        AppSettings before = CurrentSettings;
        switch (stepper)
        {
            case DashboardAction.RadiusDown:
                if (mode == TeleportMode.Sweep) sweepSettings = sweepSettings with { Width = SweepControls.Default.Width };
                else settings = settings with { Radius = CircleControls.Default.Radius };
                break;
            case DashboardAction.PointsDown:
                if (mode == TeleportMode.Sweep) sweepSettings = sweepSettings with { Rows = SweepControls.Default.Rows };
                else settings = settings with { Points = CircleControls.Default.Points };
                break;
            case DashboardAction.IntervalDown:
                if (mode == TeleportMode.Normal) turnSettings = turnSettings with { TransitionMs = TurnControls.Default.TransitionMs };
                else if (mode == TeleportMode.Sweep) sweepSettings = sweepSettings with { IntervalMs = SweepControls.Default.IntervalMs };
                else settings = settings with { IntervalMs = CircleControls.Default.IntervalMs };
                break;
            case DashboardAction.SweepPointsDown: sweepSettings = sweepSettings with { PointsPerRow = SweepControls.Default.PointsPerRow }; break;
            case DashboardAction.RowDistanceDown: sweepSettings = sweepSettings with { RowDistance = SweepControls.Default.RowDistance }; break;
            case DashboardAction.CustomIntervalDown: ChangePatternSettings(stepper, SavedPattern.DefaultIntervalMs); break;
            case DashboardAction.TurnDown: turnSettings = turnSettings with { Multiplier = TurnControls.Default.Multiplier }; break;
            case DashboardAction.MultiplierDown: dragSettings = dragSettings with { Multiplier = DragControls.Default.Multiplier }; break;
            case DashboardAction.StrengthDown: dragSettings = dragSettings with { AccelerationStrength = DragControls.Default.AccelerationStrength }; break;
            case DashboardAction.TurnDragDown: turnDragSteps = fresh.TurnDragSteps; break;
            case DashboardAction.TurnStrengthDown: turnStrength = fresh.TurnStrength; break;
            case DashboardAction.FlySpeedDown:
                flySpeed = fresh.FlySpeed;
                if (flyTopSpeed > 0) flyTopSpeed = Math.Max(flySpeed, flyTopSpeed);
                break;
            case DashboardAction.FlyTopSpeedDown: flyTopSpeed = Math.Max(fresh.FlyTopSpeed, flySpeed); break;
            case DashboardAction.BoostSpeedDown: flyBoostSpeed = fresh.FlyBoostSpeed; break;
            case DashboardAction.FlyAccelerationDown: flyAcceleration = fresh.FlyAcceleration; break;
            case DashboardAction.FlySmoothingDown: flyRotationSmoothing = fresh.FlyRotationSmoothing; break;
            case DashboardAction.FlyPitchDown: flyPitchOffset = fresh.FlyPitchOffset; break;
            case DashboardAction.FlyYawDown: flyYawOffset = fresh.FlyYawOffset; break;
            case DashboardAction.GravityDown:
                ref int gravity = ref (mode == TeleportMode.Fly ? ref flightGravity : ref (RegularDragSettings ? ref spaceDragGravity : ref gravity3D));
                gravity = mode == TeleportMode.Fly ? fresh.FlightGravity ?? 0 : RegularDragSettings ? fresh.SpaceDragGravity : fresh.Gravity3D ?? 0;
                break;
            case DashboardAction.ResistanceDown:
                if (mode == TeleportMode.Fly) flightResistance = fresh.FlightResistance ?? 80;
                else if (RegularDragSettings) spaceDragResistance = fresh.SpaceDragResistance;
                else { glideResistance = fresh.GlideResistance; if (resistanceLocked) spinResistance = glideResistance; }
                break;
            case DashboardAction.SpinDown:
                spinResistance = fresh.SpinResistance ?? AppSettings.DefaultResistance;
                if (resistanceLocked) glideResistance = spinResistance;
                break;
            case DashboardAction.BrakeStrengthDown:
                BrakeStrengthForMode = (mode == TeleportMode.ControllerTurn ? fresh.SpaceDrag3DBrakeStrength : fresh.SpaceDragBrakeStrength) ?? AppSettings.DefaultBrakeStrength;
                break;
            case DashboardAction.FloorOffsetDown:
                if (RegularDragSettings) (spaceDragFloorOffsetCm, spaceDragFloorOffsetAuto) = (fresh.SpaceDragFloorOffsetCm, fresh.SpaceDragFloorOffsetAuto);
                else (floorOffsetCm, floorOffsetAuto) = (fresh.FloorOffsetCm, fresh.FloorOffsetAuto);
                break;
            case DashboardAction.CeilingDown:
                ceilingCm = AppSettings.DefaultCeilingCm;
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = AppClock.Ms + 5500;
                break;
            case DashboardAction.HoverIntensityDown:
                bobbingIntensity = AppSettings.DefaultBobbingIntensity;
                break;
            case DashboardAction.BobbingTimeDown: bobbingTimeTenths = AppSettings.DefaultBobbingTimeTenths; break;
            case DashboardAction.FlightLineDown: flightDirectionLineCm = fresh.FlightDirectionLineCm ?? AppSettings.DefaultFlightDirectionLineCm; break;
            case DashboardAction.WristSizeDown:
                wristMenuSizePercent = fresh.WristMenuSizePercent;
                wristSizeExact = wristMenuSizePercent;
                break;
            case DashboardAction.WristTransparencyDown:
                wristMenuTransparency = fresh.WristMenuTransparency;
                wristMenuPointedTransparency = WristMenu.LimitPointed(wristMenuPointedTransparency, wristMenuTransparency);
                break;
            case DashboardAction.WristHideAngleDown: wristMenuHideAngle = fresh.WristMenuHideAngle; break;
            case DashboardAction.WristPointedDown: wristMenuPointedTransparency = WristMenu.LimitPointed(fresh.WristMenuPointedTransparency, wristMenuTransparency); break;
            case DashboardAction.WristColumnsDown: ResizeWristGrid(fresh.WristMenuColumns, wristRows); break;
            case DashboardAction.WristRowsDown: ResizeWristGrid(wristColumns, fresh.WristMenuRows); break;
            case DashboardAction.AustralianCeilingDown:
                ceilingCm = AppSettings.DefaultCeilingCm;
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = AppClock.Ms + 5500;
                break;
            case DashboardAction.AustralianGravityDown: australianGravity = AppSettings.DefaultAustralianGravity; break;
            case DashboardAction.AustralianFlipDown: australianFlipMs = AppSettings.DefaultAustralianFlipMs; break;
            case DashboardAction.AustralianDelayDown: australianGravityDelayMs = AppSettings.DefaultAustralianGravityDelayMs; break;
            case DashboardAction.SpidermanFlipDown: spidermanFlipMs = AppSettings.DefaultSpidermanFlipMs; break;
            case DashboardAction.SpidermanDelayDown: spidermanGravityDelayMs = AppSettings.DefaultSpidermanGravityDelayMs; break;
            case DashboardAction.SpidermanCeilingDown:
                ceilingCm = AppSettings.DefaultCeilingCm;
                spidermanCeilingOff = false;
                ShowSpidermanCeilingPreview();
                break;
            case DashboardAction.SpidermanWalkSpeedDown: spidermanWalkSpeed = AppSettings.DefaultSpidermanWalkSpeed; break;
            case DashboardAction.DirectWalkSpeedDown: directWalkSpeed = AppSettings.DefaultDirectWalkSpeed; break;
            case DashboardAction.DirectWalkTurnDown: directWalkTurnMultiplier = AppSettings.DefaultDirectWalkTurnMultiplier; break;
        }
        if (settingsFile is not null && before != CurrentSettings)
            saveSettingsAt = AppClock.Ms + 250;
    }

    /// <summary>
    /// Every +/- stepper: holding it repeats (fast advance, see <see cref="RepeatStep"/>). The self-test checks this against every
    /// <see cref="DashboardAction"/> named ...Up or ...Down, so a new stepper cannot be left out.
    /// </summary>
    internal static bool IsStepAction(DashboardAction action) => action is
        DashboardAction.RadiusDown or DashboardAction.RadiusUp or
        DashboardAction.PointsDown or DashboardAction.PointsUp or DashboardAction.IntervalDown or DashboardAction.IntervalUp or
        DashboardAction.FlyPitchDown or DashboardAction.FlyPitchUp or DashboardAction.FlyYawDown or DashboardAction.FlyYawUp or
        DashboardAction.FlyTopSpeedDown or DashboardAction.FlyTopSpeedUp or DashboardAction.FlyAccelerationDown or DashboardAction.FlyAccelerationUp or DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp or
        DashboardAction.FlySpeedDown or DashboardAction.FlySpeedUp or DashboardAction.MultiplierDown or DashboardAction.MultiplierUp or DashboardAction.TurnDown or DashboardAction.TurnUp or
        DashboardAction.StrengthDown or DashboardAction.StrengthUp or
        DashboardAction.CustomIntervalDown or DashboardAction.CustomIntervalUp or DashboardAction.SweepPointsDown or DashboardAction.SweepPointsUp or DashboardAction.RowDistanceDown or DashboardAction.RowDistanceUp or
        DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
        DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp or
        DashboardAction.SpinDown or DashboardAction.SpinUp or DashboardAction.TurnDragDown or DashboardAction.TurnDragUp or
        DashboardAction.TurnStrengthDown or DashboardAction.TurnStrengthUp or DashboardAction.FloorOffsetDown or DashboardAction.FloorOffsetUp or
        DashboardAction.CeilingDown or DashboardAction.CeilingUp or DashboardAction.WristSizeDown or DashboardAction.WristSizeUp or
        DashboardAction.WristTransparencyDown or DashboardAction.WristTransparencyUp or DashboardAction.WristHideAngleDown or DashboardAction.WristHideAngleUp or
        DashboardAction.WristPointedDown or DashboardAction.WristPointedUp or
        DashboardAction.FlightLineDown or DashboardAction.FlightLineUp or
        DashboardAction.HoverIntensityDown or DashboardAction.HoverIntensityUp or DashboardAction.BobbingTimeDown or DashboardAction.BobbingTimeUp or DashboardAction.BoostSpeedDown or DashboardAction.BoostSpeedUp or
        DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp or
        DashboardAction.AustralianCeilingDown or DashboardAction.AustralianCeilingUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
        DashboardAction.AustralianFlipDown or DashboardAction.AustralianFlipUp or DashboardAction.AustralianDelayDown or DashboardAction.AustralianDelayUp or
        DashboardAction.SpidermanFlipDown or DashboardAction.SpidermanFlipUp or DashboardAction.SpidermanDelayDown or DashboardAction.SpidermanDelayUp or
        DashboardAction.SpidermanWalkSpeedDown or DashboardAction.SpidermanWalkSpeedUp or DashboardAction.SpidermanCeilingDown or DashboardAction.SpidermanCeilingUp or
        DashboardAction.DirectWalkSpeedDown or DashboardAction.DirectWalkSpeedUp or DashboardAction.DirectWalkTurnDown or DashboardAction.DirectWalkTurnUp;

    /// <summary>Whether holding this stepper may keep repeating in the current page and mode (the press itself always acts once).</summary>
    private bool RepeatAllowed(DashboardAction action) => action switch
    {
        DashboardAction.WristSizeDown or DashboardAction.WristSizeUp or DashboardAction.WristTransparencyDown or DashboardAction.WristTransparencyUp or
            DashboardAction.WristHideAngleDown or DashboardAction.WristHideAngleUp or DashboardAction.WristPointedDown or DashboardAction.WristPointedUp =>
            settingsOpen && wristSettingsOpen && !wristLayoutOpen && wristMenuHand != WristMenuHand.Off,
        DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp => WristEditorOpen,
        DashboardAction.FlightLineDown or DashboardAction.FlightLineUp => settingsOpen && !wristSettingsOpen && !debugPageOpen && !centerColorPickerOpen,
        DashboardAction.AustralianCeilingDown or DashboardAction.AustralianCeilingUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
            DashboardAction.AustralianFlipDown or DashboardAction.AustralianFlipUp or DashboardAction.AustralianDelayDown or DashboardAction.AustralianDelayUp => GimmicksViewOpen && !settingsOpen && gimmickIndex == Gimmicks.AustralianPage,
        DashboardAction.SpidermanFlipDown or DashboardAction.SpidermanFlipUp or DashboardAction.SpidermanDelayDown or DashboardAction.SpidermanDelayUp or
            DashboardAction.SpidermanWalkSpeedDown or DashboardAction.SpidermanWalkSpeedUp or DashboardAction.SpidermanCeilingDown or DashboardAction.SpidermanCeilingUp =>
            GimmicksViewOpen && !settingsOpen && gimmickIndex == Gimmicks.SpidermanPage,
        DashboardAction.DirectWalkSpeedDown or DashboardAction.DirectWalkSpeedUp or DashboardAction.DirectWalkTurnDown or DashboardAction.DirectWalkTurnUp =>
            GimmicksViewOpen && !settingsOpen && gimmickIndex == Gimmicks.DirectWalkPage,
        DashboardAction.HoverIntensityDown or DashboardAction.HoverIntensityUp or DashboardAction.BobbingTimeDown or DashboardAction.BobbingTimeUp =>
            GimmicksViewOpen && !settingsOpen && gimmickIndex == Gimmicks.BobbingPage && idleBobbing,
        _ when settingsOpen || infoOpen || GimmicksViewOpen => false,
        DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp => mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn,
        DashboardAction.MultiplierDown or DashboardAction.MultiplierUp => mode == TeleportMode.SpaceDrag,
        DashboardAction.StrengthDown or DashboardAction.StrengthUp => RegularDragSettings,
        DashboardAction.FlyPitchDown or DashboardAction.FlyPitchUp or DashboardAction.FlyYawDown or DashboardAction.FlyYawUp =>
            mode == TeleportMode.Fly && flyDirection != DragPivot.Headset,
        DashboardAction.FlySpeedDown or DashboardAction.FlySpeedUp or DashboardAction.FlyTopSpeedDown or DashboardAction.FlyTopSpeedUp or
            DashboardAction.FlyAccelerationDown or DashboardAction.FlyAccelerationUp or DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp => mode == TeleportMode.Fly,
        DashboardAction.BoostSpeedDown or DashboardAction.BoostSpeedUp => mode == TeleportMode.Fly,
        DashboardAction.IntervalDown or DashboardAction.IntervalUp when mode == TeleportMode.Normal =>
            turnSettings.SmoothTransition,
        DashboardAction.TurnDown or DashboardAction.TurnUp => mode == TeleportMode.Normal && turnSettings.Enabled,
        DashboardAction.CustomIntervalDown or DashboardAction.CustomIntervalUp => mode == TeleportMode.Custom,
        DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
            DashboardAction.FloorOffsetDown or DashboardAction.FloorOffsetUp or DashboardAction.CeilingDown or DashboardAction.CeilingUp => IsDragMode,
        DashboardAction.SpinDown or DashboardAction.SpinUp or DashboardAction.TurnDragDown or DashboardAction.TurnDragUp => mode == TeleportMode.ControllerTurn,
        DashboardAction.TurnStrengthDown or DashboardAction.TurnStrengthUp => mode == TeleportMode.ControllerTurn,
        _ => mode is TeleportMode.Circle or TeleportMode.Sweep
    };

    private void RepeatStep()
    {
        if (repeatedStep == DashboardAction.None) return;
        bool validMode = RepeatAllowed(repeatedStep);
        if (!validMode || (repeatingInVr && (!dashboardAvailable || !DashboardActiveNow())))
        {
            repeatedStep = DashboardAction.None;
            return;
        }
        long now = AppClock.Ms;
        if (now < repeatAt) return;
        // Once the interval is shorter than a frame, one tick does every repeat that is due (up to MaxRepeatsPerTick; a backlog past that is dropped).
        var step = repeatedStep;
        for (int repeats = 0; repeatAt <= now && repeatedStep == step; repeats++)
        {
            if (repeats == MaxRepeatsPerTick)
            {
                repeatAt = now;
                break;
            }
            HandleAction(step);
            repeatAt += RepeatIntervalMs(step, (long)repeatAt - repeatPressedAt);
        }
    }

    /// <summary>Every time a stepper has been held this much longer (counted from the press), it repeats twice as fast again.</summary>
    internal const int RepeatSpeedUpMs = 3000;
    /// <summary>The doubling stops here (about a billion times the start rate), so a hold of any length keeps a valid interval.</summary>
    private const int MaxRepeatDoublings = 30;
    /// <summary>Most repeats a single tick does, so a very long hold never stalls the app.</summary>
    internal const int MaxRepeatsPerTick = 200;

    /// <summary>
    /// Time between repeats of a held stepper: 90 ms (45 ms for the percentage ones), halved after 3 s held, halved again after 6 s,
    /// 9 s and so on (every <see cref="RepeatSpeedUpMs"/>).
    /// </summary>
    internal static double RepeatIntervalMs(DashboardAction step, long heldMs)
    {
        double interval = step switch
        {
            DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
            DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
            DashboardAction.SpinDown or DashboardAction.SpinUp or
            DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp or
            DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp => 45,
            _ => 90
        };
        int doublings = heldMs <= RepeatSpeedUpMs ? 0 : (int)Math.Min(MaxRepeatDoublings, (heldMs - 1) / RepeatSpeedUpMs);
        return interval / (1L << doublings);
    }
}
