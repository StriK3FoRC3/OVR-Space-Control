// Program: self-test checks for the Auto Floor offset: settings (missing field loads as Auto, round trip), the stepper (Auto below 0 cm, text, reset, per mode), the bounce math and the driver's bounce floor.
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal static partial class Program
{
    private static void TestFloorOffsetAuto()
    {
        // Settings: a file without the new fields loads as Auto in both modes (the cm values stay), fresh defaults are Auto, both states survive a save and load.
        string path = Path.Combine(Path.GetTempPath(), "ovr-floor-offset-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{ "SpaceDragFloorOffsetCm": 170, "FloorOffsetCm": 70, "SpaceDragFloorBounce": true }""");
            var old = new SettingsFile(path).Load();
            Check(old is { SpaceDragFloorOffsetAuto: true, SpaceDrag3DFloorOffsetAuto: true, SpaceDragFloorOffsetCm: 170, SpaceDrag3DFloorOffsetCm: 70, SpaceDragFloorBounce: true } &&
                AppSettings.FreshDefaults is { SpaceDragFloorOffsetAuto: true, SpaceDrag3DFloorOffsetAuto: true },
                "A settings file without the Auto floor offset fields loads as Auto in Space Drag and 3D Space Drag (the cm values stay), and fresh defaults are Auto");
            var manual3D = AppSettings.FreshDefaults with { SpaceDragFloorOffsetAuto = true, SpaceDrag3DFloorOffsetAuto = false, SpaceDrag3DFloorOffsetCm = 35 };
            new SettingsFile(path).Save(manual3D);
            var first = new SettingsFile(path).Load();
            new SettingsFile(path).Save(first with { SpaceDragFloorOffsetAuto = false, SpaceDrag3DFloorOffsetAuto = true, SpaceDragFloorOffsetCm = 90 });
            var second = new SettingsFile(path).Load();
            Check(first is { SpaceDragFloorOffsetAuto: true, SpaceDrag3DFloorOffsetAuto: false, SpaceDrag3DFloorOffsetCm: 35 } && second is { SpaceDragFloorOffsetAuto: false, SpaceDrag3DFloorOffsetAuto: true, SpaceDragFloorOffsetCm: 90 },
                "Both Auto floor offset states (on and off, in each mode) survive a save and load");
        }
        finally { File.Delete(path); }

        // Stepper: Auto is the lowest step, each mode keeps its own value, the text says Auto, the triple-press reset gives Auto.
        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.SpaceDrag);
        bool fresh = window.PanelStateNow.FloorOffsetAuto && DashboardPanel.FloorOffsetText(window.PanelStateNow) == "Auto";
        window.Act(DashboardAction.FloorOffsetDown);
        bool downAtAuto = window.PanelStateNow.FloorOffsetAuto;
        window.Act(DashboardAction.FloorOffsetUp);
        bool upFromAuto = window.PanelStateNow is { FloorOffsetAuto: false, FloorOffsetCm: 0 } && DashboardPanel.FloorOffsetText(window.PanelStateNow) == "0";
        window.Act(DashboardAction.FloorOffsetUp);
        bool five = window.PanelStateNow is { FloorOffsetAuto: false, FloorOffsetCm: 5 } && DashboardPanel.FloorOffsetText(window.PanelStateNow) == "5";
        window.Act(DashboardAction.FloorOffsetDown);
        window.Act(DashboardAction.FloorOffsetDown);
        bool backToAuto = window.PanelStateNow.FloorOffsetAuto && window.SettingsNow is { SpaceDragFloorOffsetAuto: true, SpaceDragFloorOffsetCm: 0 };
        window.SelectMode(TeleportMode.SpaceDrag3D);
        bool own3D = window.PanelStateNow.FloorOffsetAuto && window.SettingsNow.SpaceDrag3DFloorOffsetAuto;
        window.Act(DashboardAction.FloorOffsetUp);
        for (int i = 0; i < 4; i++) window.Act(DashboardAction.FloorOffsetUp);
        window.SelectMode(TeleportMode.SpaceDrag);
        bool separate = window.PanelStateNow.FloorOffsetAuto && window.SettingsNow is { SpaceDragFloorOffsetAuto: true, SpaceDrag3DFloorOffsetAuto: false, SpaceDrag3DFloorOffsetCm: 20 };
        window.Act(DashboardAction.FloorOffsetUp);
        for (int i = 0; i < 100; i++) window.Act(DashboardAction.FloorOffsetUp);
        bool top = window.PanelStateNow is { FloorOffsetAuto: false, FloorOffsetCm: 300 };
        window.ResetStepper(DashboardAction.FloorOffsetDown);
        bool reset = window.PanelStateNow.FloorOffsetAuto && window.SettingsNow is { SpaceDragFloorOffsetAuto: true, SpaceDrag3DFloorOffsetAuto: false, SpaceDrag3DFloorOffsetCm: 20 };
        window.SelectMode(TeleportMode.SpaceDrag3D);
        window.ResetStepper(DashboardAction.FloorOffsetDown);
        bool reset3D = window.PanelStateNow.FloorOffsetAuto && window.SettingsNow is { SpaceDrag3DFloorOffsetAuto: true, SpaceDragFloorOffsetAuto: true };
        var shown = DashboardPanel.ModeRows(window.PanelStateNow).Where(c => c.Label == "Floor offset (cm)" || c.Action is DashboardAction.FloorOffsetDown || c.Up is DashboardAction.FloorOffsetUp).ToArray();
        bool repeats = MainWindow.IsStepAction(DashboardAction.FloorOffsetDown) && MainWindow.IsStepAction(DashboardAction.FloorOffsetUp);
        Check(fresh && downAtAuto && upFromAuto && five && backToAuto && own3D && separate && top && reset && reset3D && repeats && shown.Length > 0,
            "Floor offset: Auto is the step below 0 cm (Down at 0 gives Auto, Up from Auto gives 0, Down at Auto stays), the text says Auto, a reset gives Auto, each mode keeps its own, hold-to-repeat still works");
        Check(MainWindow.StepFloorOffset(300, false, true) == (300, false) && MainWindow.StepFloorOffset(0, false, false) == (0, true) &&
            MainWindow.StepFloorOffset(0, true, true) == (0, false) && MainWindow.StepFloorOffset(170, true, false) == (170, true) && MainWindow.StepFloorOffset(10, false, false) == (5, false),
            "The Floor offset step keeps 5 cm steps between 0 and 300 and the Auto step below 0");

        // Bounce math: with Auto the floor test measures the feet against 0, whatever the head height; a manual value still measures the head.
        const float acceleration = -9.80665f;
        float AutoCut(float feet, float head, float movement, out float reflection, float up = 1)
        {
            // Upside down the fall speed is turned over too.
            reflection = MainWindow.BounceStep(up, ref movement, -3 * up, acceleration, 0, true, false, head, feet, 0, 3);
            return movement;
        }
        float standing = AutoCut(.03f, 1.7f, -.05f, out float standingReflection);
        float sitting = AutoCut(.03f, 1.0f, -.05f, out float sittingReflection);
        float above = AutoCut(.2f, 1.0f, -.05f, out float aboveReflection);
        Check(MathF.Abs(standing + .03f) < 1e-6f && standing == sitting && standingReflection < 0 && standingReflection == sittingReflection && above == -.05f && aboveReflection == 1,
            "Auto floor bounce: an upright fall is cut where the feet reach 0 with the head at 1.7 m and at 1.0 m alike, and falls on above it");
        float manual = -.05f;
        float manualFar = MainWindow.BounceStep(1, ref manual, -3, acceleration, 0, true, false, 1.0f, 1.0f, .7f, 3);
        float manualNear = -.05f;
        float manualHit = MainWindow.BounceStep(1, ref manualNear, -3, acceleration, 0, true, false, .72f, .72f, .7f, 3);
        Check(manual == -.05f && manualFar == 1 && MathF.Abs(manualNear + .02f) < 1e-6f && manualHit < 0,
            "A manual floor offset still bounces when the head comes down to it, not before");
        // Australian upside down: the feet height is up * (play space height - rest), and the cut movement brings it to exactly 0.
        float restOffset = 2.27f, offsetY = 2.24f, upsideDown = -1, feetUpsideDown = upsideDown * (offsetY - restOffset);
        float ceilingFall = AutoCut(feetUpsideDown, 1.4f, .05f, out float upsideDownReflection, upsideDown);
        Check(MathF.Abs(feetUpsideDown - .03f) < 1e-5f && MathF.Abs(ceilingFall - .03f) < 1e-5f && MathF.Abs(feetUpsideDown + upsideDown * ceilingFall) < 1e-5f && upsideDownReflection < 0,
            "Auto floor bounce upside down (Australian): the feet height is up * (height - rest) and the cut movement lands it on 0");
        // Spiderman on a surface: the feet height is the head's surface distance minus the live standing height.
        float surface = 1.05f, standingHead = 1.02f, feetOnWall = surface - standingHead;
        float wallFall = AutoCut(feetOnWall, surface, -.05f, out float wallReflection);
        Check(MathF.Abs(wallFall + .03f) < 1e-5f && wallReflection < 0 && MathF.Abs(feetOnWall + wallFall) < 1e-5f,
            "Auto floor bounce on a Spiderman surface: the feet height is the surface distance minus the standing head height");
        // The ceiling test keeps measuring the head.
        float ceilingMove = .2f;
        float ceilingReflection = MainWindow.BounceStep(1, ref ceilingMove, 3, acceleration, 0, false, true, 2.9f, .5f, 0, 3);
        Check(MathF.Abs(ceilingMove - .1f) < 1e-5f && ceilingReflection < 0, "The ceiling bounce still measures the head with Floor offset Auto");
        // The window's own bounce works on the feet height without a head (no VR here), and a fall above 0 is left alone.
        using var bounceWindow = new MainWindow(connectOnShow: false);
        var (bounceMove, bounceSpeed) = bounceWindow.FloorBounceForTest(-.05f, -3, .03f);
        var (freeMove, freeSpeed) = bounceWindow.FloorBounceForTest(-.05f, -3, .2f);
        Check(MathF.Abs(bounceMove + .03f) < 1e-6f && bounceSpeed > 0 && freeMove == -.05f && freeSpeed == -3,
            "The window's floor bounce with a feet height works without a head: it bounces at feet height 0 and leaves a fall above it alone");

        // 3D Space Drag with the driver: the Auto bounce floor equals the driver's no-bounce floor, and SetBounceFloor writes only that field.
        string channel = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
        using var shared = MemoryMappedFile.CreateNew(channel, 528);
        using var view = shared.CreateViewAccessor(0, 528);
        view.Write(0, 4321);
        view.Write(12, Environment.TickCount);
        view.Write(524, Environment.TickCount);
        view.Write(376, 2);
        view.Write(420, 2);
        using var driver = new RotationDriver(channel);
        driver.Poll();
        var tilted = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .3f)),
            Vector3.Transform(Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .3f)), Vector3.UnitZ, new Vector3(.4f, .6f, -.2f));
        var rawHead = new Vector3(.3f, 1.1f, .5f);
        float auto = RotationDriver.AutoBounceFloor(tilted, rawHead);
        driver.Finish(false, 100, 100, tilted, auto, 50, true, 0, null, force: true);
        // The driver's own no-bounce floor (Driver.cpp): dot(raw, normal) - the floor plane's offset the app wrote with the normal.
        var normal = new Vector3(view.ReadSingle(32), view.ReadSingle(36), view.ReadSingle(40));
        float driverFloor = Vector3.Dot(rawHead, normal) - view.ReadSingle(44);
        bool written = MathF.Abs(view.ReadSingle(52) - auto) < 1e-6f && MathF.Abs(auto - driverFloor) < 1e-5f && view.ReadInt32(28) == 1;
        int command = view.ReadInt32(4), gravity = view.ReadInt32(48);
        float plane = view.ReadSingle(44), ceiling = view.ReadSingle(56);
        driver.SetBounceFloor(.12f);
        Check(written && MathF.Abs(view.ReadSingle(52) - .12f) < 1e-6f && view.ReadInt32(4) == command && view.ReadInt32(28) == 1 && view.ReadInt32(48) == gravity &&
            view.ReadSingle(44) == plane && view.ReadSingle(56) == ceiling && MathF.Abs(normal.Y - Vector3.Dot(tilted.Rotate(Vector3.UnitY), Vector3.UnitY)) < 1e-6f,
            "The Auto bounce floor handed to the driver equals its no-bounce floor (dot(raw head, up) minus the plane offset), and SetBounceFloor rewrites only that field");

        // The head the app reads has the driver's offset in it (lift 5 m plus a roll); the driver's floor uses its own unmoved head.
        var offsetTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .4f);
        var offsetShift = new Vector3(.7f, 5f, -.3f);
        var seenHead = offsetShift + Vector3.Transform(rawHead, offsetTurn);
        float expectedFloor = Vector3.Dot(rawHead, tilted.Rotate(Vector3.UnitY)) - Vector3.Dot(tilted.Position, tilted.Rotate(Vector3.UnitY));
        float movedFloor = RotationDriver.AutoBounceFloor(tilted, MainWindow.UnmovedHead(seenHead, offsetShift, offsetTurn));
        float naiveFloor = RotationDriver.AutoBounceFloor(tilted, seenHead);
        Check(MathF.Abs(movedFloor - expectedFloor) < 1e-4f && MathF.Abs(naiveFloor - expectedFloor) > 1,
            "With a driver offset (lift 5 m, roll) the Auto bounce floor is taken from the unmoved head, not the head the app reads");
        float lift = Vector3.Dot(tilted.Rotate(Vector3.UnitY), seenHead - rawHead);
        Check(MathF.Abs(MainWindow.DriverHeight(tilted, seenHead, offsetShift, offsetTurn, null) - lift) < 1e-4f &&
            MathF.Abs(MainWindow.DriverHeight(tilted, seenHead, offsetShift, offsetTurn, .3f) - (Vector3.Dot(tilted.Rotate(Vector3.UnitY), seenHead - tilted.Position) - .3f)) < 1e-4f,
            "The driver drag height with Auto is the head's lift along the floor normal under a driver offset; a manual floor measures the seen head above the floor level");
    }
}
