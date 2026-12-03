// Program: self-test checks for Spiderman mode's ceiling: touching it from a wall or the floor, the 180 degree roll, Next wall from it, no ceiling, a low or changed ceiling,
// the ceiling height setting, the grid choice, and the fall to the real floor after turning off from it.
using System.Numerics;

internal static partial class Program
{
    private static void SpidermanCeilingChecks(string savedPath)
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = .001f) => Vector3.Distance(a, b) < tolerance;
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        Vector3 Standing(Vector3 tracking) => turnedOrigin.Unrotate(tracking - turnedOrigin.Position);
        Vector3 StandingDirection(SpaceFlip flip, Vector3 standingDirection) => turnedOrigin.Unrotate(flip.Rotate(turnedOrigin.Rotate(standingDirection)));
        SpidermanView ViewAt(Vector3 standingHead, Vector3 forward, float offset = .3f) => new(turnedOrigin, standingHead, forward, turnedOrigin.Transform(standingHead), offset);
        SpaceFlip? OnWall(SpidermanFlipper mode, IReadOnlyList<DragWall> set, long at, SpidermanView view, int flipMs, int delayMs, float ceiling = 0)
        {
            mode.Step(true, true, set, ceiling, at, () => view, flipMs, delayMs, out _);
            mode.NextWall(set.Count);
            mode.Step(true, true, set, ceiling, at, () => view, flipMs, delayMs, out var onWall);
            return onWall;
        }
        Vector3 Finish(SpidermanFlipper flipper, IReadOnlyList<DragWall> set, long began, int flipMs, SpidermanView view, ref SpaceFlip? flip, float ceiling = 0)
        {
            Vector3 slidTotal = flipper.Slide;
            for (int ms = 20; ms <= flipMs; ms += 20)
            {
                flipper.Step(true, true, set, ceiling, began + ms, () => view, flipMs, 1000, out flip);
                slidTotal += flipper.Slide;
            }
            return slidTotal;
        }
        // The user stays 1.4 m tall whatever the test turned the seen world by: the offset is set so the head's real height (the flip taken out) is that.
        Func<SpidermanView?> Tall(SpidermanFlipper mode, SpidermanView view) => () => view with { Offset = mode.RealHeadHeight(view with { Offset = 0 }) - 1.4f };
        Vector3 head = new(0, 1.7f, 0);
        var highView = ViewAt(new(0, 1.7f, -.6f), new(0, 0, -1)); // on the north wall: 1.7 m above the floor

        // The ceiling (the plane Y = h, normal -Y): wall -> ceiling is +90 degrees about Y x the wall's normal, the head slid down so it ends the standing height below the ceiling.
        const float ceilingH = 2.5f;
        var onCeiling = new SpidermanFlipper();
        long ceilingAt = 2_000_000;
        var wallBeforeCeiling = OnWall(onCeiling, room, ceilingAt, highView, 400, 1000, ceilingH);
        onCeiling.Step(true, true, room, ceilingH, ceilingAt + 400, () => highView, 400, 1000, out wallBeforeCeiling);
        var nearCeiling = ViewAt(new(0, 2.2f, -.6f), new(0, 0, -1)); // 30 cm below the ceiling
        bool ceilingLocked = !onCeiling.Step(true, true, room, ceilingH, ceilingAt + 900, () => nearCeiling, 400, 1000, out _) && !onCeiling.OnCeiling;
        bool toCeiling = onCeiling.Step(true, true, room, ceilingH, ceilingAt + 1500, () => nearCeiling, 400, 1000, out var ceilingFlip) && onCeiling.Event == "ceiling" && onCeiling.OnCeiling && !onCeiling.OnFloor && onCeiling.Turning;
        Vector3 ceilingSlide = Finish(onCeiling, room, ceilingAt + 1500, 400, nearCeiling, ref ceilingFlip, ceilingH);
        Vector3 realBeforeCeiling = Vector3.Transform(nearCeiling.SeenHead - wallBeforeCeiling!.Value.Translation, Quaternion.Conjugate(wallBeforeCeiling.Value.Rotation));
        Vector3 landedOnCeiling = new Vector3(0, 2.2f, -.6f) + ceilingSlide;
        Check(ceilingLocked && toCeiling && !onCeiling.Turning && onCeiling.OnCeiling && Near(ceilingSlide, -Vector3.UnitY * 1.1f, .002f) && !onCeiling.GravityDelayed(ceilingAt + 1500) &&
            Near(StandingDirection(ceilingFlip!.Value, Vector3.UnitY), -Vector3.UnitY) && Near(ceilingFlip.Value.Apply(realBeforeCeiling), nearCeiling.SeenHead, .002f) &&
            MathF.Abs(SpidermanFlipper.AxisAngle(Quaternion.Normalize(ceilingFlip.Value.Rotation * Quaternion.Conjugate(wallBeforeCeiling.Value.Rotation))).Angle - MathF.PI / 2) < .001f &&
            Near(onCeiling.SurfaceNormal(room), -Vector3.UnitY) && MathF.Abs(onCeiling.SurfaceDistance(room, landedOnCeiling) - onCeiling.RestDistance) < .002f,
            "Touching the ceiling from a wall (within 40 cm, not within a second of a switch) turns 90 degrees about Y x the wall's normal, slides the head down to the standing height below it, no gravity delay, head fixed; up is -Y there");
        // Ceiling -> wall: -90 degrees about Y x the new wall's normal, up becomes that wall's normal, the feet slid onto it.
        var eastFromCeiling = ViewAt(new(1.65f, 1.1f, -.6f), new(0, 0, -1));
        bool ceilingWallLocked = !onCeiling.Step(true, true, room, ceilingH, ceilingAt + 2000, Tall(onCeiling, eastFromCeiling), 400, 1000, out _) && onCeiling.OnCeiling;
        bool ceilingToWall = onCeiling.Step(true, true, room, ceilingH, ceilingAt + 3000, Tall(onCeiling, eastFromCeiling), 400, 1000, out var fromCeilingFlip) && onCeiling.Event == "touch" && onCeiling.Wall == 1 && !onCeiling.OnCeiling && onCeiling.Turning;
        Vector3 fromCeilingSlide = Finish(onCeiling, room, ceilingAt + 3000, 400, eastFromCeiling, ref fromCeilingFlip, ceilingH);
        Check(ceilingWallLocked && ceilingToWall && !onCeiling.Turning && Near(StandingDirection(fromCeilingFlip!.Value, Vector3.UnitY), room[1].Normal) && Near(fromCeilingSlide, room[1].Normal * (1.4f - .35f), .002f) &&
            MathF.Abs(SpidermanFlipper.AxisAngle(Quaternion.Normalize(fromCeilingFlip.Value.Rotation * Quaternion.Conjugate(ceilingFlip!.Value.Rotation))).Angle - MathF.PI / 2) < .001f && !onCeiling.GravityDelayed(ceilingAt + 3000),
            "Touching a wall from the ceiling turns -90 degrees about Y x its normal (up becomes the wall's normal) and slides the user along it onto it, no gravity delay");
        // Floor <-> ceiling: a 180 degree roll about the horizontal forward; looking straight up uses the top of the head, then X.
        var rollFlipper = new SpidermanFlipper();
        long rollAt = 2_100_000;
        rollFlipper.Step(true, true, room, ceilingH, rollAt, () => highView, 0, 1000, out _);
        bool rollsUp = rollFlipper.Step(true, true, room, ceilingH, rollAt + 1500, Tall(rollFlipper, nearCeiling), 0, 1000, out var rolledUp) && rollFlipper.Event == "ceiling" && rollFlipper.OnCeiling && !rollFlipper.OnFloor;
        Vector3 rollAxis = SpidermanFlipper.AxisAngle(rolledUp!.Value.Rotation).Axis;
        bool halfTurn = MathF.Abs(SpidermanFlipper.AxisAngle(rolledUp.Value.Rotation).Angle - MathF.PI) < .001f && MathF.Abs(MathF.Abs(Vector3.Dot(rollAxis, turnedOrigin.Rotate(new(0, 0, -1)))) - 1) < .001f &&
            Near(StandingDirection(rolledUp.Value, Vector3.UnitY), -Vector3.UnitY) && Near(Standing(rolledUp.Value.Apply(nearCeiling.SeenHead)), nearCeiling.Head) && Near(rollFlipper.Slide, -Vector3.UnitY * 1.1f, .002f);
        var lowOnCeiling = ViewAt(new(0, .3f, -.6f), new(0, 0, -1));
        bool rollsDown = rollFlipper.Step(true, true, room, ceilingH, rollAt + 3000, Tall(rollFlipper, lowOnCeiling), 0, 1000, out var rolledDown) && rollFlipper.Event == "floor" && rollFlipper.OnFloor && !rollFlipper.OnCeiling &&
            SpidermanFlipper.AxisAngle(rolledDown!.Value.Rotation).Angle < .001f && Near(StandingDirection(rolledDown.Value, Vector3.UnitY), Vector3.UnitY) && Near(rollFlipper.Slide, Vector3.UnitY * 1.1f, .002f);
        var straightUp = new SpidermanFlipper();
        straightUp.Step(true, true, room, ceilingH, rollAt, () => highView, 0, 1000, out _);
        straightUp.Step(true, true, room, ceilingH, rollAt + 1500, () => nearCeiling with { Forward = Vector3.UnitY, Up = new(1, 0, 0) }, 0, 1000, out var upRoll);
        var noHorizontal = new SpidermanFlipper();
        noHorizontal.Step(true, true, room, ceilingH, rollAt, () => highView, 0, 1000, out _);
        noHorizontal.Step(true, true, room, ceilingH, rollAt + 1500, () => nearCeiling with { Forward = Vector3.UnitY, Up = Vector3.UnitY }, 0, 1000, out var xRoll);
        bool fallbackAxes = MathF.Abs(MathF.Abs(Vector3.Dot(SpidermanFlipper.AxisAngle(upRoll!.Value.Rotation).Axis, turnedOrigin.Rotate(Vector3.UnitX))) - 1) < .001f &&
            MathF.Abs(MathF.Abs(Vector3.Dot(SpidermanFlipper.AxisAngle(xRoll!.Value.Rotation).Axis, turnedOrigin.Rotate(Vector3.UnitX))) - 1) < .001f;
        Check(rollsUp && halfTurn && rollsDown && fallbackAxes, "Floor to ceiling and back is a 180 degree roll about the head's horizontal forward (the top of the head's way, then X, when looking straight up), sliding to the standing height; two rolls are the identity");
        // Next wall from the ceiling goes to the wall the user faces (one wall is enough); from a wall it still cycles.
        var fromCeiling = new SpidermanFlipper();
        long fromCeilingAt = 2_200_000;
        fromCeiling.Step(true, true, room, ceilingH, fromCeilingAt, () => highView, 0, 1000, out _);
        fromCeiling.Step(true, true, room, ceilingH, fromCeilingAt + 1500, () => nearCeiling, 0, 1000, out _);
        var facingEastUp = ViewAt(new(0, 1.1f, -.6f), new(1, 0, 0));
        bool nextFromCeiling = fromCeiling.OnCeiling && fromCeiling.NextWall(4) == SpidermanNext.Started;
        bool wentEastFromCeiling = fromCeiling.Step(true, true, room, ceilingH, fromCeilingAt + 1600, () => facingEastUp, 0, 1000, out var eastFromCeilingFlip) && fromCeiling.Event == "next" && fromCeiling.Wall == 1 && !fromCeiling.OnCeiling &&
            Near(StandingDirection(eastFromCeilingFlip!.Value, Vector3.UnitY), room[1].Normal) && fromCeiling.GravityDelayed(fromCeilingAt + 2599) && !fromCeiling.GravityDelayed(fromCeilingAt + 2600);
        var oneOnCeiling = new SpidermanFlipper();
        DragWall[] only = [room[0]];
        oneOnCeiling.Step(true, true, only, ceilingH, fromCeilingAt, () => highView, 0, 1000, out _);
        oneOnCeiling.Step(true, true, only, ceilingH, fromCeilingAt + 1500, () => nearCeiling, 0, 1000, out _);
        bool oneWallEnough = oneOnCeiling.OnCeiling && oneOnCeiling.NextWall(1) == SpidermanNext.Started;
        Check(nextFromCeiling && wentEastFromCeiling && oneWallEnough, "Next wall from the ceiling turns onto the wall the user faces (with the gravity delay); one wall is enough");
        // No ceiling (height 0): never touched, however high the head. The last height stays while standing on the ceiling; a changed positive height applies live. The views keep the user 1.4 m tall (only the play space moves them).
        var none = new SpidermanFlipper();
        OnWall(none, room, 2_300_000, highView, 0, 1000);
        bool never = true;
        for (int ms = 1500; ms < 6000; ms += 100) never &= !none.Step(true, true, room, 0, 2_300_000 + ms, () => ViewAt(new(0, 2.6f, -.6f), new(0, 0, -1)), 0, 1000, out _) && !none.OnCeiling;
        var kept = new SpidermanFlipper();
        OnWall(kept, room, 2_400_000, highView, 0, 1000, ceilingH);
        kept.Step(true, true, room, ceilingH, 2_400_000 + 1500, Tall(kept, nearCeiling), 0, 1000, out _);
        Vector3 onTheCeiling = new(0, 1.1f, -.6f);
        bool keeps = kept.OnCeiling && !kept.Step(true, true, room, 0, 2_400_000 + 1600, Tall(kept, ViewAt(onTheCeiling, new(0, 0, -1))), 0, 1000, out _) && kept.OnCeiling && MathF.Abs(kept.SurfaceDistance(room, onTheCeiling) - 1.4f) < .001f;
        kept.Step(true, true, room, 2.8f, 2_400_000 + 1700, Tall(kept, ViewAt(onTheCeiling, new(0, 0, -1))), 0, 1000, out _);
        bool live = MathF.Abs(kept.SurfaceDistance(room, onTheCeiling) - 1.7f) < .001f;
        kept.Stop();
        bool stopped = !kept.Active && !kept.OnCeiling && !kept.OnFloor;
        Check(never && keeps && live && stopped, "With no ceiling (0) it is never touch-picked; on the ceiling the last height is kept when the setting goes to 0, a changed height applies live, and Stop clears it");
        // The user's frame on the ceiling: -Y maps to +Y (a half turn about X), +Y stays, a wall's normal still maps to +Y.
        bool frameCeiling = Near(Vector3.Transform(-Vector3.UnitY, SpidermanFlipper.UserFrame(-Vector3.UnitY)), Vector3.UnitY) && Near(Vector3.Transform(Vector3.UnitY, SpidermanFlipper.UserFrame(Vector3.UnitY)), Vector3.UnitY) &&
            Near(Vector3.Transform(room[1].Normal, SpidermanFlipper.UserFrame(room[1].Normal)), Vector3.UnitY);
        Check(frameCeiling, "The user's frame takes the ceiling's normal (-Y) to +Y as well as a wall's, and +Y stays");


        // A low ceiling: the height in use is at least the standing height plus 60 cm, so the head never lands below the floor or within reach of it.
        var lowCeiling = new SpidermanFlipper();
        long lowAt = 2_500_000;
        var lowStart = ViewAt(new(0, 1.0f, -.6f), new(0, 0, -1), -.4f); // standing height 1.4 m
        lowCeiling.Step(true, true, room, 1.8f, lowAt, () => lowStart, 0, 1000, out _);
        bool clamped = MathF.Abs(lowCeiling.CeilingHeight - 2.0f) < .001f;
        var reachesLow = ViewAt(new(0, 1.7f, -.6f), new(0, 0, -1), -.4f);
        bool lowTouch = lowCeiling.Step(true, true, room, 1.8f, lowAt + 1500, Tall(lowCeiling, reachesLow), 0, 1000, out _) && lowCeiling.OnCeiling && Near(lowCeiling.Slide, -Vector3.UnitY * 1.1f, .002f);
        Vector3 landedLow = new Vector3(0, 1.7f, -.6f) + lowCeiling.Slide;
        bool staysOnLowCeiling = true;
        for (int ms = 100; ms <= 3000; ms += 100) staysOnLowCeiling &= !lowCeiling.Step(true, true, room, 1.8f, lowAt + 1500 + ms, Tall(lowCeiling, ViewAt(landedLow, new(0, 0, -1), -.4f)), 0, 1000, out _) && lowCeiling.OnCeiling;
        // And the other way: from a wall to the floor under that low ceiling, then 3 s at the landed head (1.4 m up, 60 cm under the ceiling).
        var lowWall = new SpidermanFlipper();
        OnWall(lowWall, room, lowAt, lowStart, 0, 1000, 1.8f);
        bool lowToFloor = lowWall.Step(true, true, room, 1.8f, lowAt + 1500, Tall(lowWall, ViewAt(new(0, .3f, -.6f), new(0, 0, -1), -.4f)), 0, 1000, out _) && lowWall.OnFloor;
        Vector3 landedFloor = new Vector3(0, .3f, -.6f) + lowWall.Slide;
        bool staysOnFloor = lowToFloor && Near(landedFloor, new(0, 1.4f, -.6f), .002f);
        for (int ms = 100; ms <= 3000; ms += 100) staysOnFloor &= !lowWall.Step(true, true, room, 1.8f, lowAt + 1500 + ms, Tall(lowWall, ViewAt(landedFloor, new(0, 0, -1), -.4f)), 0, 1000, out _) && lowWall.OnFloor;
        var plain = new SpidermanFlipper();
        plain.Step(true, true, room, 2.5f, lowAt, () => lowStart, 0, 1000, out _);
        bool heights = MathF.Abs(plain.CeilingHeight - 2.5f) < .001f && new SpidermanFlipper().CeilingHeight == 0;
        plain.Step(true, true, room, 0, lowAt + 10, () => lowStart, 0, 1000, out _);
        heights &= plain.CeilingHeight == 0;
        Check(clamped && lowTouch && staysOnLowCeiling && staysOnFloor && heights,
            "A ceiling below the standing height plus 60 cm is raised to that (1.8 m with 1.4 m standing is 2.0 m); touching it and then the floor does not bounce between them (armed from where the head lands)");
        // A changed ceiling height never picks the user up at once: it is armed only after the head was farther than 60 cm from the new plane.
        var fromOff = new SpidermanFlipper();
        long changeAt = 2_600_000;
        fromOff.Step(true, true, room, 0, changeAt, () => highView, 0, 1000, out _);
        bool offNever = true;
        for (int ms = 1100; ms <= 3000; ms += 100) offNever &= !fromOff.Step(true, true, room, ms < 2000 ? 0 : 1.0f, changeAt + ms, () => highView, 0, 1000, out _) && !fromOff.OnCeiling;
        bool offPicksAfterLeaving = !fromOff.Step(true, true, room, 1.0f, changeAt + 3100, () => ViewAt(new(0, 1.0f, -.6f), new(0, 0, -1)), 0, 1000, out _) &&
            fromOff.Step(true, true, room, 1.0f, changeAt + 3200, () => highView, 0, 1000, out _) && fromOff.OnCeiling;
        var lowered = new SpidermanFlipper();
        lowered.Step(true, true, room, 2.5f, changeAt, () => ViewAt(new(0, 1.6f, -.6f), new(0, 0, -1)), 0, 1000, out _);
        bool lowerNever = true;
        for (int ms = 1100; ms <= 3000; ms += 100) lowerNever &= !lowered.Step(true, true, room, ms < 2000 ? 2.5f : 2.0f, changeAt + ms, () => ViewAt(new(0, 1.6f, -.6f), new(0, 0, -1)), 0, 1000, out _) && !lowered.OnCeiling;
        Check(offNever && offPicksAfterLeaving && lowerNever,
            "Changing the ceiling height (Off to 1 m, 2.5 m to 2 m) with the head near the new plane does not switch; it is picked only after the head has been farther than 60 cm from it");

        // The ceiling height setting.
        using var cw = new MainWindow(connectOnShow: false);
        cw.Act(DashboardAction.Gimmicks);
        cw.Act(DashboardAction.GimmickItem + 1);
        // Ceiling height (the shared one, 100 cm and up in steps of 10, 250 by default; Spiderman keeps its own Off): defaults, limits, repeat, reset by three presses, saved and reloaded.
        bool ceilingDefault = cw.PanelStateNow.SpidermanCeilingCm == 250 && AppSettings.FreshDefaults.SharedCeilingCmSaved == 250;
        cw.Act(DashboardAction.SpidermanCeilingUp);
        bool ceilingStepped = cw.PanelStateNow.SpidermanCeilingCm == 260 && cw.SettingsNow.SharedCeilingCm == 260;
        for (int i = 0; i < 16; i++) cw.Act(DashboardAction.SpidermanCeilingDown);
        bool ceilingMin = cw.PanelStateNow.SpidermanCeilingCm == 100;
        cw.Act(DashboardAction.SpidermanCeilingDown);
        bool ceilingOff = cw.PanelStateNow.SpidermanCeilingCm == 0 && cw.SettingsNow is { SpidermanCeilingOff: true, SharedCeilingCm: 100 };
        cw.Act(DashboardAction.SpidermanCeilingDown);
        bool ceilingStaysOff = cw.PanelStateNow.SpidermanCeilingCm == 0 && cw.SettingsNow.SharedCeilingCm == 100;
        cw.Act(DashboardAction.SpidermanCeilingUp);
        bool ceilingBack = cw.PanelStateNow.SpidermanCeilingCm == 100 && cw.SettingsNow is { SpidermanCeilingOff: false, SharedCeilingCm: 100 };
        cw.Act(DashboardAction.SpidermanCeilingUp);
        bool ceilingUp = cw.PanelStateNow.SpidermanCeilingCm == 110;
        for (int press = 0; press < 3; press++)
        {
            cw.PointerAt(new Point(386, 636), true);
            cw.PointerAt(new Point(386, 636), false);
        }
        bool ceilingReset = cw.PanelStateNow.SpidermanCeilingCm == 250;
        // Triple-press reset while Off turns the ceiling on again at 250.
        for (int i = 0; i < 16; i++) cw.Act(DashboardAction.SpidermanCeilingDown);
        cw.Act(DashboardAction.SpidermanCeilingDown);
        bool offAgain = cw.PanelStateNow.SpidermanCeilingCm == 0;
        for (int press = 0; press < 3; press++)
        {
            cw.PointerAt(new Point(386, 636), true);
            cw.PointerAt(new Point(386, 636), false);
        }
        bool resetFromOff = cw.PanelStateNow.SpidermanCeilingCm == 250 && cw.SettingsNow is { SpidermanCeilingOff: false, SharedCeilingCm: 250 };
        bool ceilingRepeats = cw.RepeatAllowedNow(DashboardAction.SpidermanCeilingUp) && MainWindow.IsStepAction(DashboardAction.SpidermanCeilingDown) && MainWindow.IsStepAction(DashboardAction.SpidermanCeilingUp);
        var ceilingFile = new SettingsFile(savedPath + ".ceiling.json");
        ceilingFile.Save(new AppSettings { SharedCeilingCm = 300, SpidermanCeilingOff = true });
        bool ceilingSaved = ceilingFile.Load() is { SharedCeilingCm: 300, SpidermanCeilingOff: true };
        File.WriteAllText(savedPath + ".ceiling.json", "{ \"SpidermanFlipMs\": 700 }"); // a file from before the setting existed
        bool ceilingMigrated = ceilingFile.Load() is { SharedCeilingCmSaved: 250, SpidermanCeilingOffSaved: false, SpidermanFlipMs: 700 };
        File.Delete(savedPath + ".ceiling.json");
        Check(ceilingDefault && ceilingStepped && ceilingMin && ceilingOff && ceilingStaysOff && ceilingBack && ceilingUp && ceilingReset && offAgain && resetFromOff && ceilingRepeats && ceilingSaved && ceilingMigrated,
            "The Spiderman ceiling stepper edits the shared height (10 cm steps, 250 by default); down at 100 turns its ceiling Off (height unchanged), up turns it on again; reset gives 250 and on; repeats; saved and reloaded");
        // Stepping the ceiling to Off fades the grid that the earlier step showed; stepping it on again shows it.
        cw.Act(DashboardAction.SpidermanCeilingUp);
        bool previewShown = cw.CeilingPreviewShowingNow;
        for (int i = 0; i < 20; i++) cw.Act(DashboardAction.SpidermanCeilingDown);
        Check(previewShown && cw.PanelStateNow.SpidermanCeilingCm == 0 && !cw.CeilingPreviewShowingNow, "Stepping the Spiderman ceiling to Off fades its grid out at once instead of leaving it up");
        // The gimmick surface grid follows the open page: the Spiderman page draws Spiderman's ceiling even while Australian mode is on.
        using var surface = new MainWindow(connectOnShow: false);
        surface.AssumeDriverReady(true);
        surface.SetSpidermanWalls(room);
        surface.Act(DashboardAction.Gimmicks);
        surface.Act(DashboardAction.GimmickToggle);
        surface.Act(DashboardAction.GimmickItem + 1);
        surface.Act(DashboardAction.SpidermanCeilingUp);
        surface.Act(DashboardAction.ShowDragGrids);
        bool spidermanPageWins = surface.PanelStateNow is { AustralianMode: true } && surface.GimmickSurfaceHeightNow is { } shownHeight && MathF.Abs(shownHeight - 2.6f) < .001f;
        surface.Act(DashboardAction.GimmickItem);
        bool australianPageWins = surface.GimmickSurfaceHeightNow is { } australianHeight && MathF.Abs(australianHeight - 2.6f) < .001f;
        for (int i = 0; i < 40; i++) cw.Act(DashboardAction.SpidermanCeilingDown);
        Check(spidermanPageWins && australianPageWins, "Show boundaries draws the ceiling of the gimmick whose page is open (Spiderman's or Australian's, both the shared 2.6 m), whichever mode is on");

        // Turning off from the ceiling can leave the play space below the real floor (the head stood h - rest high): the return rises to height 0, and from above it still falls.
        foreach (float startHeight in new[] { -.9f, -.01f, .8f })
        {
            using var returning = new MainWindow(connectOnShow: false);
            var upright = new CalibrationSnapshot(turnedOrigin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
            CalibrationSnapshot shown = upright;
            var playSpace = new PlaySpace(() => shown, snapshot => shown = snapshot, () => { }, _ => throw new InvalidOperationException("A preview must leave saved calibration intact."));
            returning.UseSpaceForTest(playSpace);
            playSpace.Drag(playSpace.CurrentCalibration(), new Vector3(0, startHeight, 0));
            float began = playSpace.Offset.Y;
            long returnAt = 3_000_000;
            int ticks = 0;
            while (returning.StepFloorReturnForTest(returnAt += 16, 100) && ticks++ < 2000) { }
            Check(MathF.Abs(began - startHeight) < .001f && ticks < 2000 && MathF.Abs(playSpace.Offset.Y) < .02f,
                $"The fall to the real floor after a gimmick turns off ends at play space height 0 (+-2 cm) from {startHeight:0.00} m, below it too (ended at {playSpace.Offset.Y:0.000} m after {ticks} steps)");
        }

        // Picking the 3D Space Drag tab ends the gimmick. Once its fall to the real floor is over, 3D Space Drag falls in the driver: the app's fall flag stays off (with it on,
        // every 3D drag below 100% brake ran in the yaw-only app fallback, no pitch or roll, until a reset). Without the driver, and in Space Drag, the app's own fall takes over.
        foreach (int gimmick in new[] { 1, 0, 2 }) // Spiderman, Australian, Direct Walk
        {
            foreach (var (picked, driverAfter, appFalls) in new[] { (TeleportMode.ControllerTurn, true, false), (TeleportMode.ControllerTurn, false, true), (TeleportMode.SpaceDrag, true, true) })
            {
                using var ended = new MainWindow(connectOnShow: false);
                ended.AssumeDriverReady(true);
                ended.SetSpidermanWalls(room);
                ended.SelectMode(TeleportMode.ControllerTurn);
                ended.Act(DashboardAction.GimmickToggle + gimmick);
                bool wasOn = ended.ActiveGimmick == Gimmicks.All[gimmick] && ended.PanelStateNow.Mode == TeleportMode.SpaceDrag;
                ended.SelectMode(picked);
                bool offNow = !ended.IsGimmickOn && ended.PanelStateNow.Mode == picked && !ended.FallingNow;
                ended.AssumeDriverReady(driverAfter);
                bool landed = true;
                if (gimmick != 2) // Direct Walk has no fall to the real floor
                {
                    CalibrationSnapshot shown = new(turnedOrigin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
                    ended.UseSpaceForTest(new PlaySpace(() => shown, snapshot => shown = snapshot, () => { }, _ => throw new InvalidOperationException("A preview must leave saved calibration intact.")));
                    long at = 4_000_000;
                    int steps = 0;
                    while (ended.StepFloorReturnForTest(at += 16, 100) && steps++ < 2000) { }
                    landed = steps < 2000 && ended.FallingNow == appFalls;
                }
                Check(wasOn && offNow && landed,
                    $"Picking {picked} while {Gimmicks.All[gimmick].Name} is on ends it; after its fall to the floor {(appFalls ? "the app's fall takes over" : "3D Space Drag falls in the driver (no yaw-only app fallback)")} (driver {(driverAfter ? "ready" : "missing")})");
            }
        }
    }
}
