using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe class OpenVr : IDisposable
{
    public const int Standing = 1;
    private const string AppKey = "strik3.ovr_space_control";
    private static readonly string Assets = Path.Combine(AppContext.BaseDirectory, "SteamVR");
    private readonly nint system, input, overlay, chaperone, setup, applications;
    private ActionSet actionSet, turnSet;
    private ulong turnAction, turnTeleportAction, leftHandSource, rightHandSource;
    private bool turnSetActive;
    private long nextBindingLabelRead;
    public ControllerBindingLabels BindingLabels { get; private set; }
    private ulong teleportAction, resetAction, boostAction, aimAction, marker, laser, circleGuide;
    private ulong dashboard, dashboardIcon;
    private DashboardTexture? dashboardTexture;
    private byte[]? previousDashboardPixels;
    private bool initialized, markerVisible, laserVisible, circleGuideVisible;
    private (int CirclePoints, int Rows, int PointsPerRow, bool Random, decimal GapRatio, bool Stacked) guideLayout;
    private int guideRevision;
    private byte[]? upperGuideTexture, reversedGuideTexture;
    private readonly (ulong Handle, bool Visible, int Revision, float Width)[] upperGuides = new (ulong, bool, int, float)[SweepControls.MaxRows - 1];
    private float guideWidth;
    private bool? previewValid;
    private Color? flightLineColor;

    static OpenVr()
    {
        NativeLibrary.SetDllImportResolver(typeof(OpenVr).Assembly, (name, _, _) =>
        {
            if (name != "openvr_api") return 0;
            using var server = FindServer();
            string? serverPath = null;
            // MainModule can be denied or vanish while vrserver starts or exits; fall back to the default Steam folder.
            try { serverPath = server?.MainModule?.FileName; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            var directory = serverPath is null
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Steam", "steamapps", "common", "SteamVR", "bin", "win64")
                : Path.GetDirectoryName(serverPath)!;
            return NativeLibrary.Load(Path.Combine(directory, "openvr_api.dll"));
        });
    }

    private static Process? FindServer()
    {
        var servers = Process.GetProcessesByName("vrserver");
        foreach (var extra in servers.Skip(1)) extra.Dispose();
        return servers.FirstOrDefault();
    }

    public OpenVr()
    {
        using var server = FindServer();
        if (server is null) throw new InvalidOperationException("Waiting for SteamVR.");
        if (!WaitNamedPipe(@"\\.\pipe\SteamVR_Namespace", 2000))
        {
            int errorCode = Marshal.GetLastPInvokeError();
            throw new InvalidOperationException($"Waiting for SteamVR to respond (Windows error {errorCode}).");
        }

        VR_InitInternal(out var error, 2); // VRApplication_Overlay
        if (error != 0)
            throw new InvalidOperationException($"SteamVR connection failed ({error}). {Marshal.PtrToStringAnsi(VR_GetVRInitErrorAsEnglishDescription(error))}");
        initialized = true;
        try
        {
            system = Interface("IVRSystem_026");
            overlay = Interface("IVROverlay_028");
            input = Interface("IVRInput_011");
            chaperone = Interface("IVRChaperone_004");
            setup = Interface("IVRChaperoneSetup_006");
            applications = Interface("IVRApplications_008");

            RegisterInput();
            CreateMarker();
            CreateLaser();
            circleGuide = CreateAimOverlay(".pattern", "Pattern landing points");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool GetAutoLaunch()
    {
        bool enabled = false;
        UseString(AppKey, key => enabled = ((delegate* unmanaged<byte*, byte>)Slot(applications, 18))(key) != 0);
        return enabled;
    }

    public void SetAutoLaunch(bool enabled) => UseString(AppKey, key =>
        Check(((delegate* unmanaged<byte*, byte, int>)Slot(applications, 17))(key, enabled ? (byte)1 : (byte)0),
            "Set SteamVR auto-launch"));

    private void RegisterInput()
    {
        UseString(Path.Combine(Assets, "app.vrmanifest"), text =>
            Check(((delegate* unmanaged<byte*, byte, int>)Slot(applications, 0))(text, 0), "Register SteamVR app"));
        UseString(AppKey, text =>
            Check(((delegate* unmanaged<uint, byte*, int>)Slot(applications, 11))((uint)Environment.ProcessId, text), "Identify SteamVR app"));
        UseString(Path.Combine(Assets, "actions.json"), text =>
            Check(((delegate* unmanaged<byte*, int>)Slot(input, 0))(text), "Load controller actions"));
        actionSet.Handle = ReadHandle(1, "/actions/teleport");
        teleportAction = ReadHandle(2, "/actions/teleport/in/teleport");
        resetAction = ReadHandle(2, "/actions/teleport/in/reset");
        boostAction = ReadHandle(2, "/actions/teleport/in/boost");
        aimAction = ReadHandle(2, "/actions/teleport/in/aim");
        leftHandSource = ReadHandle(3, "/user/hand/left");
        rightHandSource = ReadHandle(3, "/user/hand/right");
        turnSet.Handle = ReadHandle(1, "/actions/turn");
        turnSet.Priority = 0x01000000; // Valve's minimum overlay-global input priority.
        turnAction = ReadHandle(2, "/actions/turn/in/stick");
        turnTeleportAction = ReadHandle(2, "/actions/turn/in/teleport");
        wristClickSet.Handle = ReadHandle(1, "/actions/wristclick");
        wristClickSet.Priority = 0x01000000;
        wristSelectAction = ReadHandle(2, "/actions/wristclick/in/select");
        wristGrabSet.Handle = ReadHandle(1, "/actions/wristmove");
        wristGrabSet.Priority = 0x01000000;
        wristGrabAction = ReadHandle(2, "/actions/wristmove/in/grab");
    }

    private ulong ReadHandle(int slot, string path)
    {
        ulong result = 0;
        UseString(path, text =>
        {
            ulong handle = 0;
            Check(((delegate* unmanaged<byte*, ulong*, int>)Slot(input, slot))(text, &handle), "Load " + path);
            result = handle;
        });
        return result;
    }

    public void OpenBindings() => UseString(AppKey, text =>
        Check(((delegate* unmanaged<byte*, ulong, ulong, byte, int>)Slot(input, 32))(text, actionSet.Handle, 0, 1),
            "Open SteamVR bindings"));

    private void CreateMarker()
    {
        marker = CreateAimOverlay(".floor", "Teleport destination");
        const int side = 128;
        var pixels = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            float radius = Vector2.Distance(new(x, y), new(63.5f));
            int index = (y * side + x) * 4;
            float ring = Math.Clamp(3.8f - MathF.Abs(radius - 56), 0, 1);
            float dot = Math.Clamp(4f - radius, 0, 1);
            pixels[index] = pixels[index + 1] = pixels[index + 2] = 255;
            pixels[index + 3] = (byte)(Math.Max(ring, dot) * 255);
        }
        UploadAimTexture(marker, pixels, side, side);
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(marker, .42f), "Size floor marker");
    }

    private const int LaserWidth = 256, LaserHeight = 4;

    private void CreateLaser()
    {
        laser = CreateAimOverlay(".laser", "Teleport laser");
        var pixels = new byte[LaserWidth * LaserHeight * 4];
        for (int y = 0; y < LaserHeight; y++)
        for (int x = 0; x < LaserWidth; x++)
        {
            int index = (y * LaserWidth + x) * 4;
            pixels[index] = pixels[index + 1] = pixels[index + 2] = 255;
            pixels[index + 3] = y is 0 or LaserHeight - 1 ? (byte)72 : (byte)240;
        }
        UploadAimTexture(laser, pixels, LaserWidth, LaserHeight);
    }

    private ulong CreateAimOverlay(string suffix, string label)
    {
        ulong handle = 0;
        UseString(AppKey + suffix, key => UseString(label, name =>
        {
            ulong result = 0;
            Check(((delegate* unmanaged<byte*, byte*, ulong*, int>)Slot(overlay, 1))(key, name, &result), "Create " + label);
            handle = result;
        }));
        return handle;
    }

    private void UploadAimTexture(ulong handle, byte[] pixels, uint width, uint height)
    {
        fixed (byte* data = pixels)
            Check(((delegate* unmanaged<ulong, byte*, uint, uint, uint, int>)Slot(overlay, 62))
                (handle, data, width, height, 4), "Upload aiming texture");
    }

    private readonly List<ulong> customDots = [];
    private byte[]? customDotTexture;
    private int visibleCustomDots;
    private bool customGuideAimed;
    private readonly List<ulong> customLines = [];
    private readonly List<bool> customLineVisible = [];
    private Vector3[] shownCustomPoints = [];
    private Vector3 shownCustomHead = new(float.NaN);
    // Head movement below this distance does not re-orient the guide overlays.
    private const float CustomGuideHeadTolerance = .01f;

    public void ShowCustomGuide(IReadOnlyList<Vector3>? points, Vector3? start, bool clearAimOnly = false)
    {
        if (clearAimOnly && points is null && customGuideAimed) return;
        customGuideAimed = start.HasValue;
        Vector3 offset = start.HasValue && points is { Count: > 0 } ? start.Value - points[0] : default;
        offset.Y = 0;
        ShowCustomDots(points, offset);
    }

    private void ShowCustomDots(IReadOnlyList<Vector3>? points, Vector3 offset)
    {
        int count = points?.Count ?? 0;
        if (count == 0)
        {
            HideCustomGuideFrom(0, 0);
            shownCustomPoints = [];
            shownCustomHead = new Vector3(float.NaN);
            return;
        }

        var (head, _) = Poses(0);
        Vector3 headPosition = head.Matrix.Position;
        bool pointsChanged = shownCustomPoints.Length != count;
        for (int i = 0; !pointsChanged && i < count; i++)
            pointsChanged = shownCustomPoints[i] != points![i] + offset;
        bool headMoved = !(Vector3.DistanceSquared(headPosition, shownCustomHead) <= CustomGuideHeadTolerance * CustomGuideHeadTolerance);
        if (!pointsChanged && !headMoved) return;

        HideCustomGuideFrom(count, count - 1);
        const int size = 32;
        if (customDotTexture is null)
        {
            customDotTexture = new byte[size * size * 4];
            var color = PatternGuideStyle.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int pixel = 4 * (y * size + x);
                float radius = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f));
                customDotTexture[pixel] = color.R;
                customDotTexture[pixel + 1] = color.G;
                customDotTexture[pixel + 2] = color.B;
                customDotTexture[pixel + 3] = (byte)(255 * Math.Clamp(14.5f - radius, 0, 1));
            }
        }
        for (int i = 0; i < count; i++)
        {
            if (i == customDots.Count)
            {
                ulong dot = CreateAimOverlay($".custom-dot-{i}", $"Custom pattern point {i + 1}");
                customDots.Add(dot);
                UploadAimTexture(dot, customDotTexture, size, size);
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(dot, .08f), "Size custom point");
            }
            Vector3 point = points![i] + offset;
            if (i > 0)
            {
                if (customLines.Count < i)
                {
                    ulong line = CreateAimOverlay($".custom-line-{i}", $"Custom path segment {i}");
                    UploadAimTexture(line, [255, 255, 255, 255], 1, 1);
                    Tint(line, PatternGuideStyle.Line);
                    customLines.Add(line);
                    customLineVisible.Add(false);
                }
                ulong handle = customLines[i - 1];
                var delta = points[i] - points[i - 1];
                float length = delta.Length();
                bool show = length > .001f;
                if (show)
                {
                    var along = delta / length;
                    var center = point - delta * .5f;
                    var side = Vector3.Cross(head.Matrix.Position - center, along);
                    if (side.LengthSquared() < 1e-8f)
                        side = Vector3.Cross(MathF.Abs(along.Y) < .9f ? Vector3.UnitY : Vector3.UnitZ, along);
                    side = Vector3.Normalize(side);
                    SetAimPose(handle, Matrix34.FromBasis(along, side, Vector3.Cross(along, side), center));
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(handle, length / .005f), "Set route line aspect");
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(handle, length), "Size route line");
                }
                bool lineVisible = customLineVisible[i - 1];
                SetAimVisible(handle, ref lineVisible, show);
                customLineVisible[i - 1] = lineVisible;
            }
            Vector3 normal = head.Matrix.Position - point;
            normal = normal.LengthSquared() > 1e-6f ? Vector3.Normalize(normal) : Vector3.UnitZ;
            var up = MathF.Abs(normal.Y) > .99f ? Vector3.UnitZ : Vector3.UnitY;
            var right = Vector3.Normalize(Vector3.Cross(up, normal));
            SetAimPose(customDots[i], Matrix34.FromBasis(right, Vector3.Cross(normal, right), normal, point));
            if (i >= visibleCustomDots)
            {
                bool visible = false;
                SetAimVisible(customDots[i], ref visible, true);
            }
        }
        visibleCustomDots = count;
        shownCustomPoints = new Vector3[count];
        for (int i = 0; i < count; i++) shownCustomPoints[i] = points![i] + offset;
        shownCustomHead = headPosition;
    }

    private void HideCustomGuideFrom(int firstDot, int firstLine)
    {
        for (int i = Math.Max(0, firstLine); i < customLines.Count; i++)
        {
            bool visible = customLineVisible[i];
            SetAimVisible(customLines[i], ref visible, false);
            customLineVisible[i] = visible;
        }
        for (int i = firstDot; i < visibleCustomDots; i++)
        {
            bool visible = true;
            SetAimVisible(customDots[i], ref visible, false);
        }
        visibleCustomDots = Math.Min(visibleCustomDots, firstDot);
    }
    private const float BoundaryGridWidth = 16f;
    private ulong ceilingGrid, ceilingGridBack;
    private bool ceilingGridVisible, ceilingGridBackVisible;
    private float ceilingGridHeight = float.NaN;

    private readonly ulong[] wallGrids = new ulong[5];
    private readonly bool[] wallGridVisible = new bool[5];
    private readonly ulong[] wallGridBack = new ulong[5];
    private readonly bool[] wallGridBackVisible = new bool[5];

    public void ShowWalls(IReadOnlyList<DragWall> walls, float opacity, DragWall? preview = null)
    {
        for (int i = 0; i < wallGrids.Length; i++)
        {
            bool previewSlot = i == wallGrids.Length - 1;
            DragWall? grid = previewSlot ? preview : i < walls.Count ? walls[i] : null;
            if (opacity <= 0 || grid is not DragWall wall)
            {
                if (wallGrids[i] != 0) SetAimVisible(wallGrids[i], ref wallGridVisible[i], false);
                if (wallGridBack[i] != 0) SetAimVisible(wallGridBack[i], ref wallGridBackVisible[i], false);
                continue;
            }
            if (wallGrids[i] == 0)
            {
                wallGrids[i] = CreateAimOverlay($".wall-{i}", $"Wall {i + 1}");
                UploadGrid(wallGrids[i]);
                wallGridBack[i] = CreateAimOverlay($".wall-back-{i}", $"Wall {i + 1} reverse");
                UploadGrid(wallGridBack[i]);
            }
            Vector3 right = Vector3.Cross(Vector3.UnitY, wall.Normal);
            Vector3 center = wall.Center with { Y = BoundaryGridWidth / 2 };
            SetAimPose(wallGrids[i], Matrix34.FromBasis(right, Vector3.UnitY, wall.Normal, center));
            SetAimPose(wallGridBack[i], Matrix34.FromBasis(-right, Vector3.UnitY, -wall.Normal, center));
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(wallGrids[i], previewSlot ? opacity * .55f : opacity), "Fade wall grid");
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(wallGridBack[i], previewSlot ? opacity * .55f : opacity), "Fade reverse wall grid");
            SetAimVisible(wallGrids[i], ref wallGridVisible[i], true);
            SetAimVisible(wallGridBack[i], ref wallGridBackVisible[i], true);
        }
    }

    private void UploadGrid(ulong handle)
    {
        const int size = 1024;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            if (x % 32 >= 2 && y % 32 >= 2 && x != size - 1 && y != size - 1) continue;
            int index = (y * size + x) * 4;
            pixels[index] = 130;
            pixels[index + 1] = 210;
            pixels[index + 2] = 255;
            pixels[index + 3] = 210;
        }
        UploadAimTexture(handle, pixels, size, size);
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(handle, BoundaryGridWidth), "Size guide grid");
    }

    private ulong centerMarker;
    private bool centerMarkerVisible;

    private int centerMarkerColor = -1;
    private int centerMarkerTransparency = -1;
    private float centerMarkerWidth;
    private float centerMarkerDistanceScale = 1f;
    private static readonly Vector3 CenterMarkerPosition = new(0, .01f, 0);

    private static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0, 1);
        return MathF.Sqrt((px - ax - t * dx) * (px - ax - t * dx) + (py - ay - t * dy) * (py - ay - t * dy));
    }

    public void ShowPlaySpaceCenter(bool show, int rgb, int transparency, int sizePercent, bool scaleWithDistance)
    {
        if (!show)
        {
            if (centerMarker != 0) SetAimVisible(centerMarker, ref centerMarkerVisible, false);
            return;
        }

        if (centerMarker == 0)
        {
            centerMarker = CreateAimOverlay(".play-space-center", "Play space center");
            const int size = 128;
            var pixels = new byte[size * size * 4];
            const float radius = 8f;
            const float halfLength = 39f;
            const float diagonal = .70710678f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + y - size + 1) * diagonal;
                float v = (x - y) * diagonal;
                float pastU = Math.Max(0, Math.Abs(u) - halfLength);
                float pastV = Math.Max(0, Math.Abs(v) - halfLength);
                float first = MathF.Sqrt(v * v + pastU * pastU);
                float second = MathF.Sqrt(u * u + pastV * pastV);
                // Blend the strokes where they meet to round the inside corners.
                const float joinRadius = 4f;
                float overlap = Math.Max(0, joinRadius - Math.Abs(first - second));
                float distance = Math.Min(first, second) - overlap * overlap / (4 * joinRadius);
                const float ringRadius = 56f;
                const float ringHalfWidth = 3.5f;
                float ringDistance = Math.Abs(MathF.Sqrt(u * u + v * v) - ringRadius);
                // Chevron between the X and the ring at the top of the texture: the overlay's up axis is the play
                // space forward (-Z), so it points the way the play space faces when centered.
                const float arrowHalfWidth = 2.75f;
                float arrowDistance = SegmentDistance(x - 63.5f, y - 63.5f, 0, -46, -13, -34);
                arrowDistance = Math.Min(arrowDistance, SegmentDistance(x - 63.5f, y - 63.5f, 0, -46, 13, -34));
                float edgeDistance = Math.Min(Math.Min(distance - radius, ringDistance - ringHalfWidth), arrowDistance - arrowHalfWidth);
                int index = (y * size + x) * 4;
                byte shade = (byte)(255 * Math.Clamp(-edgeDistance - 1f, 0f, 1f));
                pixels[index] = pixels[index + 1] = pixels[index + 2] = shade;
                pixels[index + 3] = (byte)(255 * Math.Clamp(.5f - edgeDistance, 0f, 1f));
            }
            UploadAimTexture(centerMarker, pixels, size, size);
        }
        if (!centerMarkerVisible)
        {
            // Normal Space Drag moves the headset through the standing coordinate space.
            var pose = Matrix34.FromBasis(Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY, CenterMarkerPosition);
            SetAimPose(centerMarker, pose);
            centerMarkerDistanceScale = 1f;
        }

        if (scaleWithDistance)
        {
            var head = HeadPose(Standing);
            float distance = Vector3.Distance(head.Matrix.Position, CenterMarkerPosition);
            // The size slider sets the width at a viewing distance of two meters.
            if (head.Tracked && float.IsFinite(distance))
                centerMarkerDistanceScale = Math.Clamp(MathF.Sqrt(distance / 2f), .85f, 1.75f);
        }
        else centerMarkerDistanceScale = 1f;

        float width = .2f * sizePercent / 100f * centerMarkerDistanceScale;
        if (Math.Abs(width - centerMarkerWidth) > width * .0025f)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))
                (centerMarker, width), "Size play space center");
            centerMarkerWidth = width;
        }
        if (centerMarkerColor != rgb)
        {
            Tint(centerMarker, Color.FromArgb(unchecked((int)0xff000000) | rgb));
            centerMarkerColor = rgb;
        }
        if (centerMarkerTransparency != transparency)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))
                (centerMarker, 1f - transparency / 100f), "Set play space center opacity");
            centerMarkerTransparency = transparency;
        }
        SetAimVisible(centerMarker, ref centerMarkerVisible, true);
    }

    private ulong floorGrid;
    private bool floorGridVisible;
    private float floorGridHeight;

    public void ShowFloor(float? height)
    {
        if (height is not float floor)
        {
            if (floorGrid != 0) SetAimVisible(floorGrid, ref floorGridVisible, false);
            return;
        }

        if (floorGrid == 0)
        {
            floorGrid = CreateAimOverlay(".boundary-floor", "Floor boundary");
            UploadGrid(floorGrid);
        }
        if (!floorGridVisible || floor != floorGridHeight)
        {
            var (head, _) = Poses(0);
            Vector3 center = head.Tracked ? head.Matrix.Position : Vector3.Zero;
            SetAimPose(floorGrid, new Matrix34(1, 0, 0, center.X, 0, 0, 1, floor + .015f, 0, -1, 0, center.Z));
            floorGridHeight = floor;
        }
        SetAimVisible(floorGrid, ref floorGridVisible, true);
    }
    public void ShowCeiling(float height, float opacity)
    {
        if (opacity <= 0)
        {
            if (ceilingGrid != 0) SetAimVisible(ceilingGrid, ref ceilingGridVisible, false);
            if (ceilingGridBack != 0) SetAimVisible(ceilingGridBack, ref ceilingGridBackVisible, false);
            return;
        }

        if (ceilingGrid == 0)
        {
            ceilingGrid = CreateAimOverlay(".ceiling", "Ceiling height preview");
            UploadGrid(ceilingGrid);
            ceilingGridBack = CreateAimOverlay(".ceiling-back", "Ceiling reverse");
            UploadGrid(ceilingGridBack);
        }

        if (!ceilingGridVisible || height != ceilingGridHeight)
        {
            var (head, _) = Poses(0);
            Vector3 center = head.Tracked ? head.Matrix.Position : Vector3.Zero;
            SetAimPose(ceilingGrid, new Matrix34(1, 0, 0, center.X, 0, 0, -1, height, 0, 1, 0, center.Z));
            SetAimPose(ceilingGridBack, new Matrix34(1, 0, 0, center.X, 0, 0, 1, height, 0, -1, 0, center.Z));
            ceilingGridHeight = height;
        }
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(ceilingGrid, opacity), "Fade ceiling grid");
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(ceilingGridBack, opacity), "Fade reverse ceiling grid");
        SetAimVisible(ceilingGrid, ref ceilingGridVisible, true);
        SetAimVisible(ceilingGridBack, ref ceilingGridBackVisible, true);
    }
    public void Preview(AimPreview? aim, Vector3 eye = default, CircleControls? circle = null, SweepControls? sweep = null)
    {
        if (aim is AimPreview current && previewValid != current.CanTeleport)
        {
            Tint(marker, current.CanTeleport ? PatternGuideStyle.Point : InterfaceStyle.PointerRed);
            Tint(laser, current.CanTeleport ? PatternGuideStyle.Line : InterfaceStyle.PointerRed);
            previewValid = current.CanTeleport;
            flightLineColor = null;
        }

        if (aim?.FloorPoint is Vector3 target)
        {
            // The overlay faces upward, with its center just above the tracking floor.
            var pose = new Matrix34(1, 0, 0, target.X, 0, 0, 1, .015f, 0, -1, 0, target.Z);
            SetAimPose(marker, pose);
        }
        SetAimVisible(marker, ref markerVisible, aim?.FloorPoint is not null);

        ShowDirectionLine(aim, eye);
        if (aim is { CanTeleport: true, FloorPoint: Vector3 center } && (circle.HasValue || sweep.HasValue))
        {
            var layout = (CirclePoints: circle?.Points ?? 0, Rows: sweep?.Rows ?? 0,
                PointsPerRow: sweep?.PointsPerRow ?? 0, Random: sweep?.Random ?? circle?.Random ?? false, GapRatio: sweep is { } spacing ? spacing.EffectiveRowDistance / spacing.Width : 0, Stacked: sweep?.Stacked ?? false);
            if (guideLayout != layout)
            {
                byte[] texture = sweep is { } sweepStyle ? SweepGuide.MakeTexture(sweepStyle) : CircleGuide.MakeTexture(layout.CirclePoints, layout.Random);
                UploadAimTexture(circleGuide, texture, CircleGuide.Size, CircleGuide.Size);
                guideLayout = layout;
                guideRevision++;
                upperGuideTexture = reversedGuideTexture = null;
            }
            float width = sweep is { } rows
                ? SweepGuide.OverlayWidth(rows)
                : (float)circle!.Value.Radius / CircleGuide.RadiusFraction;
            if (guideWidth != width)
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))
                    (circleGuide, width), "Size pattern guide");
                guideWidth = width;
            }
            var pose = sweep is { } sweepPose ? SweepGuide.Pose(center, eye, sweepPose)
                : CircleGuide.Pose(center, FloorPattern.StartAngle(center, eye));
            SetAimPose(circleGuide, pose);
            SetAimVisible(circleGuide, ref circleGuideVisible, true);
            PreviewUpperLayers(sweep, pose, width);
        }
        else
        {
            SetAimVisible(circleGuide, ref circleGuideVisible, false);
            PreviewUpperLayers(null, default, 0);
        }
    }

    private void PreviewUpperLayers(SweepControls? sweep, Matrix34 pose, float width)
    {
        int upperCount = (sweep?.Layers ?? 1) - 1;
        for (int i = 0; i < upperGuides.Length; i++)
        {
            ref var layer = ref upperGuides[i];
            if (i >= upperCount)
            {
                if (layer.Handle != 0) SetAimVisible(layer.Handle, ref layer.Visible, false);
                continue;
            }
            var settings = sweep!.Value;
            if (layer.Handle == 0)
                layer.Handle = CreateAimOverlay($".pattern-layer-{i + 1}", $"Sweep layer {i + 2}");
            if (layer.Revision != guideRevision)
            {
                byte[] texture = i % 2 == 0
                    ? (reversedGuideTexture ??= SweepGuide.MakeTexture(settings, markStart: false, reverse: true))
                    : (upperGuideTexture ??= SweepGuide.MakeTexture(settings, markStart: false));
                UploadAimTexture(layer.Handle, texture, CircleGuide.Size, CircleGuide.Size);
                layer.Revision = guideRevision;
            }
            if (layer.Width != width)
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(layer.Handle, width), "Size sweep layer");
                layer.Width = width;
            }
            SetAimPose(layer.Handle, pose.Translate(SweepGuide.LayerOffset(settings, i + 1)));
            SetAimVisible(layer.Handle, ref layer.Visible, true);
        }
    }

    public void ShowDirectionLine(AimPreview? aim, Vector3 eye = default, Color? flightColor = null, float flightOpacity = 1f)
    {
        var beam = aim?.Laser(eye);
        if (beam is { } line)
        {
            if (flightColor is Color color && flightLineColor != color)
            {
                Tint(laser, color);
                flightLineColor = color;
                previewValid = null;
            }
            SetLaserOpacity(flightColor.HasValue ? flightOpacity : 1f);
            float thickness = flightColor.HasValue ? .006f : .009f;
            float texelAspect = line.Length / (thickness * LaserWidth / LaserHeight);
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(laser, texelAspect), "Set laser aspect ratio");
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(laser, line.Length), "Size laser");
            SetAimPose(laser, line.Pose);
        }
        SetAimVisible(laser, ref laserVisible, beam.HasValue);
    }

    /// <summary>
    /// The flight direction line, rigidly attached to a controller: aim and eye are in that controller's local frame, so the
    /// play space moving or the driver rotating cannot make it lag. Any later <see cref="ShowDirectionLine"/> places it absolutely again.
    /// </summary>
    public void ShowControllerDirectionLine(uint device, AimPreview localAim, Vector3 localEye, Color color, float opacity = 1f)
    {
        if (localAim.Laser(localEye) is not { } line) { ShowDirectionLine(null); return; }
        if (flightLineColor != color)
        {
            Tint(laser, color);
            flightLineColor = color;
            previewValid = null;
        }
        SetLaserOpacity(opacity);
        float texelAspect = line.Length / (.006f * LaserWidth / LaserHeight);
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(laser, texelAspect), "Set laser aspect ratio");
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(laser, line.Length), "Size laser");
        var relative = line.Pose;
        // SetOverlayTransformTrackedDeviceRelative (IVROverlay_028 slot 35).
        Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(laser, device, &relative), "Attach flight direction line");
        SetAimVisible(laser, ref laserVisible, true);
    }

    private float laserOpacity = 1f;

    /// <summary>The laser doubles as the flight direction line, which honors the play space center transparency.</summary>
    private void SetLaserOpacity(float opacity)
    {
        opacity = Math.Clamp(opacity, 0f, 1f);
        if (opacity == laserOpacity) return;
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(laser, opacity), "Set flight direction line opacity");
        laserOpacity = opacity;
    }

    private void SetAimPose(ulong handle, Matrix34 pose) =>
        Check(((delegate* unmanaged<ulong, int, Matrix34*, int>)Slot(overlay, 33))(handle, Standing, &pose), "Position aim overlay");

    private void Tint(ulong handle, Color color) =>
        Check(((delegate* unmanaged<ulong, float, float, float, int>)Slot(overlay, 14))
            (handle, color.R / 255f, color.G / 255f, color.B / 255f), "Color aim overlay");

    private void SetAimVisible(ulong handle, ref bool visible, bool show)
    {
        if (show == visible) return;
        Check(((delegate* unmanaged<ulong, int>)Slot(overlay, show ? 43 : 44))(handle), "Set aim overlay visibility");
        visible = show;
    }

    public bool QuitRequested()
    {
        // The Windows VREvent_t has a 16-byte header and a 48-byte data union.
        uint* data = stackalloc uint[16];
        while (((delegate* unmanaged<uint*, uint, byte>)Slot(system, 30))(data, 64) != 0)
            if (data[0] == 700) return true;
        return false;
    }

    public int Calibration => ((delegate* unmanaged<int>)Slot(chaperone, 0))();
    public bool DashboardVisible => ((delegate* unmanaged<byte>)Slot(overlay, 68))() != 0;
    public bool DashboardActive => dashboard != 0 &&
        ((delegate* unmanaged<ulong, byte>)Slot(overlay, 69))(dashboard) != 0;

    public void CreateDashboard()
    {
        UseString(AppKey, key => UseString("OVR Space Control", name =>
        {
            ulong panel = 0, icon = 0;
            Check(((delegate* unmanaged<byte*, byte*, ulong*, ulong*, int>)Slot(overlay, 67))
                (key, name, &panel, &icon), "Create SteamVR dashboard");
            dashboard = panel;
            dashboardIcon = icon;
        }));
        Check(((delegate* unmanaged<ulong, int, int>)Slot(overlay, 50))(dashboard, 1), "Enable dashboard controller input");
        var scale = new Vector2(DashboardPanel.Width, DashboardPanel.Height);
        Check(((delegate* unmanaged<ulong, Vector2*, int>)Slot(overlay, 52))(dashboard, &scale), "Set dashboard input scale");
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(dashboard, 1.6f), "Size dashboard");
        UseString(Path.Combine(Assets, "dashboard-icon.png"), path =>
            Check(((delegate* unmanaged<ulong, byte*, int>)Slot(overlay, 63))(dashboardIcon, path), "Set dashboard icon"));
        int adapter = -1;
        ((delegate* unmanaged<int*, void>)Slot(system, 8))(&adapter); // GetDXGIOutputInfo
        dashboardTexture = DashboardTexture.TryCreate(adapter);
        if (dashboardTexture is not null)
            ((delegate* unmanaged<ulong, int, int>)Slot(overlay, 28))(dashboard, 1); // Gamma color space
    }

    public void OpenDashboard() => UseString(AppKey, key =>
        ((delegate* unmanaged<byte*, void>)Slot(overlay, 72))(key));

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
        if (dashboardTexture is not { } texture) return false;
        var native = new OverlayTexture(texture.Upload(bgra), 0, 1); // DirectX, gamma-encoded BGRA
        if (native.Handle != 0 &&
            ((delegate* unmanaged<ulong, OverlayTexture*, int>)Slot(overlay, 60))(dashboard, &native) == 0)
            return true;
        Trace.WriteLine("SteamVR shared dashboard texture submission failed. Falling back to raw pixels.");
        texture.Dispose();
        dashboardTexture = null;
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct OverlayTexture(nint Handle, int Type, int ColorSpace);

    private ulong nameKeyboardToken;
    public bool NameKeyboardOpen { get; private set; }

    public int ShowNameKeyboard(string name, string title = "Pattern name")
    {
        if (NameKeyboardOpen) return 0;
        int error = 0;
        ulong token = ++nameKeyboardToken;
        UseString(title, description => UseString(name, existing =>
        {
            const uint modal = 1 << 1;
            error = ((delegate* unmanaged<ulong, int, int, uint, byte*, uint, byte*, ulong, int>)Slot(overlay, 75))
                (dashboard, 0, 0, modal, description, 32, existing, token);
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

    public (DigitalAction Teleport, DigitalAction Reset, float Stick, bool StickBound) ReadControls(bool turn = false)
    {
        UpdateActionSets(turn);
        AnalogAction axis = default;
        DigitalAction action = default;
        if (turn)
        {
            Check(((delegate* unmanaged<ulong, AnalogAction*, uint, ulong, int>)Slot(input, 6))
                (turnAction, &axis, (uint)sizeof(AnalogAction), 0), "Read right stick");
            action = ReadDigitalAction(turnTeleportAction, "Read Space Turn teleport button");
        }
        if (action.Active == 0) action = ReadDigitalAction(teleportAction, "Read teleport button");
        return (action, ReadDigitalAction(resetAction, "Read reset button"), axis.X, axis.Active != 0);
    }


    /// <summary>Flight boost button; read after <see cref="ReadControls"/> so the action set is current.</summary>
    public bool BoostHeld() => ReadDigitalAction(boostAction, "Read flight boost button").Held;

    public void ReleaseTurn()
    {
        if (turnSetActive) UpdateActionSets(false);
    }

    private const int OverlayGlobalPriority = 0x01000000; // Valve's minimum overlay-global input priority.

    private void UpdateActionSets(bool turn)
    {
        ActionSet* sets = stackalloc ActionSet[4];
        uint count = 0;
        ulong pointerHand = WristPointer switch { WristMenuHand.Left => leftHandSource, WristMenuHand.Right => rightHandSource, _ => 0 };
        // Moving the wrist menu happens with the SteamVR dashboard open, where normal-priority sets get no input.
        // While armed, read Action at overlay-global priority for the pointing hand only.
        sets[count++] = WristGrabArmed && pointerHand != 0
            ? actionSet with { Priority = OverlayGlobalPriority, RestrictedToDevice = pointerHand }
            : actionSet;
        if (turn) sets[count++] = turnSet;
        // The wrist sets also run at overlay-global priority, restricted to the pointing hand and only while needed,
        // so they take that hand's trigger/grip from the game (and from Action) only while it's using the wrist menu.
        if (pointerHand != 0)
        {
            if (WristClickArmed) sets[count++] = wristClickSet with { RestrictedToDevice = pointerHand };
            if (WristGrabArmed) sets[count++] = wristGrabSet with { RestrictedToDevice = pointerHand };
        }
        Check(((delegate* unmanaged<ActionSet*, uint, uint, int>)Slot(input, 4))
            (sets, (uint)sizeof(ActionSet), count), "Read controller actions");
        turnSetActive = turn;
    }

    // ---- Wrist menu ----

    /// <summary>The hand that points at / grabs the wrist menu (the one without it).</summary>
    public WristMenuHand? WristPointer { get; set; }
    /// <summary>Arms the trigger "select" set for <see cref="WristPointer"/> (outside the dashboard, while pointing at the menu).</summary>
    public bool WristClickArmed { get; set; }
    /// <summary>Arms grabbing with Action (or grip) for <see cref="WristPointer"/> (inside the dashboard, near the menu).</summary>
    public bool WristGrabArmed { get; set; }
    private ActionSet wristClickSet, wristGrabSet;
    private ulong wristSelectAction, wristGrabAction, wristCursor;
    // Two identical panel overlays: a new image goes into the hidden one, which is then swapped in,
    // so the visible panel is never the one being uploaded (raw uploads can show a blank frame).
    private readonly ulong[] wristPanels = new ulong[2];
    private readonly bool[] wristPanelVisible = new bool[2];
    private int wristFront;
    private bool wristShown, wristCursorVisible;
    private uint wristDevice = uint.MaxValue, wristCursorDevice = uint.MaxValue;
    private float wristWidth = float.NaN, wristCursorWidth = float.NaN;
    private Matrix34 wristRelative, wristCursorRelative;
    private Size wristTexture;

    /// <summary>Refreshes action state while the dashboard is open (the main loop stops calling ReadControls then).</summary>
    public void PumpInput() => UpdateActionSets(turnSetActive);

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
    /// changed: they are uploaded to the hidden panel, which is then shown before the old one is hidden. The overlay is
    /// <paramref name="width"/> metres wide whatever the texture size, so a bigger grid just needs a bigger width.
    /// </summary>
    public void ShowWristMenu(uint device, Matrix34 relative, float width, byte[]? rgba, Size texture)
    {
        if (wristPanels[0] == 0)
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
            rgba ??= new byte[texture.Width * texture.Height * 4];
            wristShown = false;
            wristTexture = Size.Empty;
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
        if (rgba is not null)
        {
            int back = wristShown ? 1 - wristFront : wristFront;
            UploadAimTexture(wristPanels[back], rgba, (uint)texture.Width, (uint)texture.Height);
            SetAimVisible(wristPanels[back], ref wristPanelVisible[back], true);
            if (back != wristFront) SetAimVisible(wristPanels[wristFront], ref wristPanelVisible[wristFront], false);
            wristFront = back;
            wristShown = true;
        }
        SetAimVisible(wristPanels[wristFront], ref wristPanelVisible[wristFront], true);
    }

    /// <summary>Pointer dot on the wrist menu; attached to the same controller so it can't lag behind the panel.</summary>
    public void ShowWristCursor(uint device, Matrix34? relative, float width)
    {
        if (relative is not Matrix34 pose)
        {
            if (wristCursor != 0) SetAimVisible(wristCursor, ref wristCursorVisible, false);
            return;
        }
        if (wristCursor == 0 || wristCursorAccent != InterfaceStyle.AccentVersion)
        {
            bool created = wristCursor == 0;
            if (created) wristCursor = CreateAimOverlay(".wrist-cursor", "Wrist menu pointer");
            wristCursorAccent = InterfaceStyle.AccentVersion;
            UploadAimTexture(wristCursor, WristMenu.RenderCursor(), WristMenu.CursorTextureSize, WristMenu.CursorTextureSize);
            // SetOverlaySortOrder (IVROverlay_028 slot 20): draw above the panel.
            if (created) Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, 20))(wristCursor, 2), "Order wrist menu pointer");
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

    private const int WristHighlightRows = (WristLayout.MaxItems + 3) / 4;
    private readonly ulong[] wristHighlights = new ulong[WristHighlightRows]; // one per menu row (button sizes differ per row)
    private readonly bool[] wristHighlightVisible = new bool[WristHighlightRows];
    private readonly Matrix34[] wristHighlightPose = new Matrix34[WristHighlightRows];
    private readonly float[] wristHighlightWidth = Enumerable.Repeat(float.NaN, WristHighlightRows).ToArray();
    private readonly uint[] wristHighlightDevice = Enumerable.Repeat(uint.MaxValue, WristHighlightRows).ToArray();
    private readonly Size[] wristHighlightSize = new Size[WristHighlightRows];

    /// <summary>
    /// Hover highlight over one wrist menu button (item index), or none (-1). Normally only moves an overlay; its texture
    /// is re-uploaded only when the button size changes (i.e. when the shown modes change).
    /// </summary>
    public void ShowWristHighlight(uint device, Matrix34 panelRelative, float panelWidth, int index, WristLayout layout)
    {
        var button = index < 0 ? Rectangle.Empty : layout.Bounds(index);
        int row = button.IsEmpty ? -1 : layout.RowOfSlot(index);
        for (int i = 0; i < wristHighlights.Length; i++)
        {
            if (i != row)
            {
                if (wristHighlights[i] != 0) SetAimVisible(wristHighlights[i], ref wristHighlightVisible[i], false);
                continue;
            }
            if (wristHighlights[i] == 0)
            {
                wristHighlights[i] = CreateAimOverlay($".wrist-hover-row{i}", "Wrist menu highlight");
                Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, 20))(wristHighlights[i], 1), "Order wrist menu highlight");
                ApplyWristOpacity();
            }
            if (button.Size != wristHighlightSize[i])
            {
                UploadAimTexture(wristHighlights[i], WristMenu.RenderHighlight(button.Size), (uint)button.Width, (uint)button.Height);
                wristHighlightSize[i] = button.Size;
            }
            float width = WristMenu.HighlightWidth(panelWidth, index, layout);
            if (width != wristHighlightWidth[i])
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristHighlights[i], width), "Size wrist menu highlight");
                wristHighlightWidth[i] = width;
            }
            var pose = WristMenu.HighlightPose(panelRelative, panelWidth, index, layout);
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
        if (wristGrabOutline == 0 || wristGrabOutlineAccent != InterfaceStyle.AccentVersion || wristGrabOutlineSize != texture)
        {
            bool created = wristGrabOutline == 0;
            if (created) wristGrabOutline = CreateAimOverlay(".wrist-grab", "Wrist menu grab outline");
            wristGrabOutlineAccent = InterfaceStyle.AccentVersion;
            wristGrabOutlineSize = texture;
            UploadAimTexture(wristGrabOutline, WristMenu.RenderGrabOutline(texture), (uint)texture.Width, (uint)texture.Height);
            if (created)
            {
                Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, 20))(wristGrabOutline, 1), "Order wrist menu grab outline");
                ApplyWristOpacity();
            }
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

    private readonly ulong[] wristOutlines = new ulong[WristLayout.MaxOutlines];
    private readonly bool[] wristOutlineVisible = new bool[WristLayout.MaxOutlines];
    private readonly Size[] wristOutlineSize = new Size[WristLayout.MaxOutlines];
    private readonly int[] wristOutlineAccent = new int[WristLayout.MaxOutlines];
    private readonly float[] wristOutlineWidth = Enumerable.Repeat(float.NaN, WristLayout.MaxOutlines).ToArray();
    private readonly float[] wristOutlineAlpha = new float[WristLayout.MaxOutlines];
    private readonly uint[] wristOutlineDevice = Enumerable.Repeat(uint.MaxValue, WristLayout.MaxOutlines).ToArray();
    private readonly Matrix34[] wristOutlinePose = new Matrix34[WristLayout.MaxOutlines];

    /// <summary>
    /// The accent outlines of the selected wrist menu buttons (the first <paramref name="count"/> entries of <paramref name="slots"/>)
    /// as their own overlays, so they keep their own opacity: the panel can be transparent while the outlines stay visible,
    /// and they still fade with the hide-at-angle fade. Overlays beyond the count are hidden.
    /// </summary>
    public void ShowWristOutlines(uint device, Matrix34 panelRelative, float panelWidth, int[] slots, int count, WristLayout layout, float alpha)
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
                wristOutlines[i] = CreateAimOverlay($".wrist-outline{i}", "Wrist menu selected outline");
                Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, 20))(wristOutlines[i], 1), "Order wrist menu selected outline");
                wristOutlineAlpha[i] = float.NaN;
            }
            if (button.Size != wristOutlineSize[i] || wristOutlineAccent[i] != InterfaceStyle.AccentVersion)
            {
                UploadAimTexture(wristOutlines[i], WristMenu.RenderSelectedOutline(button.Size), (uint)(button.Width + 2 * WristMenu.OutlinePad), (uint)(button.Height + 2 * WristMenu.OutlinePad));
                wristOutlineSize[i] = button.Size;
                wristOutlineAccent[i] = InterfaceStyle.AccentVersion;
            }
            float width = WristMenu.SelectedOutlineWidth(panelWidth, slot, layout);
            if (width != wristOutlineWidth[i])
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(wristOutlines[i], width), "Size wrist menu selected outline");
                wristOutlineWidth[i] = width;
            }
            var pose = WristMenu.HighlightPose(panelRelative, panelWidth, slot, layout);
            pose = WristMenu.Multiply(pose, Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 0, .0005f)));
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

    /// <summary>Opacity of the wrist menu panel, highlight and grab outline (the pointer dot stays solid).</summary>
    public void SetWristOpacity(float alpha)
    {
        if (alpha == wristAlpha) return;
        wristAlpha = alpha;
        ApplyWristOpacity();
    }

    private void ApplyWristOpacity()
    {
        // SetOverlayAlpha (IVROverlay_028 slot 16).
        foreach (ulong handle in wristPanels.Concat(wristHighlights).Append(wristGrabOutline))
            if (handle != 0) Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(handle, wristAlpha), "Fade wrist menu");
    }

    /// <summary>Standing-space headset pose.</summary>
    public TrackedPose StandingHeadPose() => HeadPose(Standing);

    /// <summary>Standing-space pose of any tracked device.</summary>
    public TrackedPose DevicePose(uint index)
    {
        if (index is 0 or >= 64) return default;
        TrackedPose* poses = stackalloc TrackedPose[64];
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(Standing, 0, poses, index + 1);
        return poses[index];
    }

    public void HideWristMenu()
    {
        for (int i = 0; i < wristOutlines.Length; i++)
            if (wristOutlines[i] != 0) SetAimVisible(wristOutlines[i], ref wristOutlineVisible[i], false);
        if (wristGrabOutline != 0) SetAimVisible(wristGrabOutline, ref wristGrabOutlineVisible, false);
        for (int i = 0; i < wristHighlights.Length; i++)
            if (wristHighlights[i] != 0) SetAimVisible(wristHighlights[i], ref wristHighlightVisible[i], false);
        for (int i = 0; i < wristPanels.Length; i++)
            if (wristPanels[i] != 0) SetAimVisible(wristPanels[i], ref wristPanelVisible[i], false);
        if (wristCursor != 0) SetAimVisible(wristCursor, ref wristCursorVisible, false);
    }

    public bool RefreshBindingLabels(long now)
    {
        if (now < nextBindingLabelRead) return false;
        // Keep the input state current even before the dashboard has accepted any controller input.
        UpdateActionSets(turnSetActive);
        nextBindingLabelRead = now + 1000;
        var labels = new ControllerBindingLabels(
            BindingLabel(actionSet.Handle, teleportAction), BindingLabel(actionSet.Handle, resetAction), BindingLabel(actionSet.Handle, boostAction));
        if (BindingLabels == labels) return false;
        if (DebugLog.Enabled)
            DebugLog.Write("Bindings", $"Labels: action={labels.Action ?? "unavailable"}, reset={labels.Reset ?? "unavailable"}, boost={labels.Boost ?? "unavailable"}");
        BindingLabels = labels;
        return true;
    }

    private string? BindingLabel(ulong set, ulong action)
    {
        const uint maxOrigins = 16;
        ulong* origins = stackalloc ulong[(int)maxOrigins];
        new Span<ulong>(origins, (int)maxOrigins).Clear();
        int result = ((delegate* unmanaged<ulong, ulong, ulong*, uint, int>)Slot(input, 24))
            (set, action, origins, maxOrigins);
        if (result != 0) return BindingPathLabel(action);

        const int bufferSize = 256;
        const int handAndInputSource = 1 | 4;
        byte* buffer = stackalloc byte[bufferSize];
        var names = new List<string>();
        for (int i = 0; i < maxOrigins && origins[i] != 0; i++)
        {
            result = ((delegate* unmanaged<ulong, byte*, uint, int, int>)Slot(input, 25))
                (origins[i], buffer, bufferSize, handAndInputSource);
            if (result != 0) continue;
            var bytes = new ReadOnlySpan<byte>(buffer, bufferSize);
            int end = bytes.IndexOf((byte)0);
            if (end <= 0) continue;
            string name = string.Join(" ", System.Text.Encoding.UTF8.GetString(bytes[..end])
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length != 0 && !names.Contains(name)) names.Add(name);
        }
        return names.Count == 0 ? BindingPathLabel(action) : string.Join(" / ", names);
    }

    // SteamVR can provide binding paths before it provides localized origin labels.
    private string? BindingPathLabel(ulong action)
    {
        const uint capacity = 16;
        InputBindingInfo* bindings = stackalloc InputBindingInfo[(int)capacity];
        uint count = 0;
        int result = ((delegate* unmanaged<ulong, InputBindingInfo*, uint, uint, uint*, int>)Slot(input, 27))
            (action, bindings, (uint)sizeof(InputBindingInfo), capacity, &count);
        if (result != 0) return null;

        var names = new List<string>();
        for (int i = 0; i < Math.Min(count, capacity); i++)
        {
            string device = ReadBindingString(bindings[i].Device);
            string input = ReadBindingString(bindings[i].Input);
            string slot = ReadBindingString(bindings[i].InputSlot);
            int lastSlash = input.LastIndexOf('/');
            string control = input[(lastSlash + 1)..].Replace('_', ' ');
            if (control.Length == 0) continue;
            string hand = device.EndsWith("/left", StringComparison.Ordinal) ? "Left " :
                device.EndsWith("/right", StringComparison.Ordinal) ? "Right " : "";
            string suffix = slot is "click" or "touch" ? " " + slot : "";
            string name = hand + char.ToUpperInvariant(control[0]) + control[1..] + suffix;
            if (!names.Contains(name)) names.Add(name);
        }
        return names.Count == 0 ? null : string.Join(" / ", names);
    }

    private static string ReadBindingString(byte* value)
    {
        var bytes = new ReadOnlySpan<byte>(value, 128);
        int end = bytes.IndexOf((byte)0);
        return end < 0 ? "" : System.Text.Encoding.UTF8.GetString(bytes[..end]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputBindingInfo
    {
        public fixed byte Device[128];
        public fixed byte Input[128];
        public fixed byte Mode[128];
        public fixed byte InputSlot[128];
        public fixed byte SourceType[32];
    }

    private DigitalAction ReadDigitalAction(ulong handle, string operation)
    {
        DigitalAction action = default;
        Check(((delegate* unmanaged<ulong, DigitalAction*, uint, ulong, int>)Slot(input, 5))
            (handle, &action, (uint)sizeof(DigitalAction), 0), operation);
        return action;
    }

    public uint ControllerIndex(ulong origin)
    {
        OriginInfo info = default;
        if (origin == 0 || ((delegate* unmanaged<ulong, OriginInfo*, uint, int>)Slot(input, 26))
            (origin, &info, (uint)sizeof(OriginInfo)) != 0 || info.Path == 0) return uint.MaxValue;
        return info.Device;
    }

    public (TrackedPose Head, TrackedPose Controller) Poses(ulong origin, bool raw = false, bool allowAnyAimSource = false)
    {
        OriginInfo info = default;
        if (origin != 0 && ((delegate* unmanaged<ulong, OriginInfo*, uint, int>)Slot(input, 26))
            (origin, &info, (uint)sizeof(OriginInfo)) != 0)
            info = default;
        var device = info.Device;
        TrackedPose* poses = stackalloc TrackedPose[64];
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(raw ? 2 : Standing, 0, poses, 64);
        TrackedPose controller = (info.Path != 0 && device is > 0 and < 64) ? poses[device] : default;
        if (!raw && (info.Path != 0 || allowAnyAimSource))
        {
            var aim = AimPose(Standing, info.Path);
            if (aim.Tracked) controller = aim;
        }
        return (poses[0], controller);
    }

    public TrackedPose FlightDirectionPose(DragPivot direction) => direction switch
    {
        DragPivot.LeftController => AimPose(2, leftHandSource),
        DragPivot.RightController => AimPose(2, rightHandSource),
        _ => RawDevicePose(0)
    };

    private TrackedPose AimPose(int trackingOrigin, ulong source)
    {
        PoseAction aim = default;
        int result = ((delegate* unmanaged<ulong, int, float, PoseAction*, uint, ulong, int>)Slot(input, 7))
            (aimAction, trackingOrigin, 0, &aim, (uint)sizeof(PoseAction), source);
        return result == 0 && aim.Active != 0 ? aim.Pose : default;
    }

    public uint RotationPivotIndex(DragPivot pivot)
    {
        if (pivot == DragPivot.Headset) return 0;
        if (pivot < DragPivot.FirstTracker)
            return ((delegate* unmanaged<int, uint>)Slot(system, 18))(pivot == DragPivot.LeftController ? 1 : 2);

        int ordinal = (int)(pivot - DragPivot.FirstTracker);
        foreach (uint tracker in ConnectedTrackers())
            if (ordinal-- == 0) return tracker;
        return 0;
    }

    public uint[] ConnectedTrackers()
    {
        // IVRSystem_026: GetTrackedDeviceClass is slot 20 and IsTrackedDeviceConnected slot 21 (19 is the controller role).
        var deviceClass = (delegate* unmanaged<uint, int>)Slot(system, 20);
        var connected = (delegate* unmanaged<uint, byte>)Slot(system, 21);
        var trackers = new List<uint>();
        for (uint index = 1; index < 64; index++)
            if (deviceClass(index) == 3 && connected(index) != 0) trackers.Add(index);
        return trackers.ToArray();
    }

    /// <summary>Display names ("model (serial)") of the connected trackers, in the same order as <see cref="ConnectedTrackers"/>.</summary>
    public string[] ConnectedTrackerNames() => ConnectedTrackers().Select(index =>
    {
        string model = DeviceString(index, 1003), serial = DeviceString(index, 1002); // Prop_ModelNumber_String, Prop_SerialNumber_String
        return model.Length > 0 && serial.Length > 0 ? $"{model} ({serial})" : model.Length > 0 ? model : serial.Length > 0 ? serial : "SteamVR tracker";
    }).ToArray();

    private string DeviceString(uint index, int property)
    {
        byte* buffer = stackalloc byte[256];
        int error = 0;
        // IVRSystem_026 slot 28: GetStringTrackedDeviceProperty(index, prop, buffer, size, error*), returns the length with the terminator.
        uint length = ((delegate* unmanaged<uint, int, byte*, uint, int*, uint>)Slot(system, 28))(index, property, buffer, 256, &error);
        return error != 0 || length < 2 || length > 256 ? "" : System.Text.Encoding.UTF8.GetString(buffer, (int)length - 1).Trim();
    }

    /// <summary>Debug snapshot of the installed SteamVR runtime (from vrserver itself).</summary>
    public static string DescribeRuntime()
    {
        try
        {
            using var server = FindServer();
            string? file = null;
            // MainModule can be denied or vanish while vrserver starts or exits.
            try { file = server?.MainModule?.FileName; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            if (server is null || file is null) return "SteamVR runtime: vrserver not found or not readable";
            var info = FileVersionInfo.GetVersionInfo(file);
            return $"SteamVR runtime: version {info.ProductVersion ?? info.FileVersion ?? "unknown"}, folder {Path.GetDirectoryName(file)}, vrserver pid {server.Id}";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return $"SteamVR runtime: unavailable ({ex.Message})";
        }
    }

    /// <summary>Debug snapshot of every connected device (no serial numbers).</summary>
    public string DescribeDevices()
    {
        var text = new System.Text.StringBuilder();
        var deviceClass = (delegate* unmanaged<uint, int>)Slot(system, 20);
        var connected = (delegate* unmanaged<uint, byte>)Slot(system, 21);
        for (uint index = 0; index < 64; index++)
        {
            if (connected(index) == 0) continue;
            int kind = deviceClass(index);
            string name = kind switch { 1 => "HMD", 2 => "Controller", 3 => "Tracker", 4 => "Base station", 5 => "Display redirect", _ => "Unknown" };
            // Prop_TrackingSystemName 1000, Prop_ModelNumber 1001, Prop_ManufacturerName 1005, Prop_DisplayFrequency 2002, Prop_HasDriverDirectModeComponent 6005, Prop_ControllerType 7000.
            text.Append($"  [{index}] {name} ({kind}): trackingSystem={DeviceString(index, 1000)}, model={DeviceString(index, 1001)}, manufacturer={DeviceString(index, 1005)}");
            if (kind == 2) text.Append($", controllerType={DeviceString(index, 7000)}");
            if (kind == 1)
            {
                int error = 0;
                float frequency = ((delegate* unmanaged<uint, int, int*, float>)Slot(system, 23))(index, 2002, &error);
                bool directMode = ((delegate* unmanaged<uint, int, int*, byte>)Slot(system, 22))(index, 6005, &error) != 0;
                text.Append($", displayFrequency={frequency:0.##} Hz, directModeComponent={directMode}");
            }
            text.AppendLine();
        }
        return text.Length == 0 ? "  (no connected devices)" + Environment.NewLine : text.ToString();
    }

    public TrackedPose RawDevicePose(uint index)
    {
        if (index >= 64) return default;
        TrackedPose* poses = stackalloc TrackedPose[64];
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(2, 0, poses, index + 1);
        return poses[index];
    }

    public TrackedPose RawHeadPose() => HeadPose(2);

    private TrackedPose HeadPose(int trackingOrigin)
    {
        TrackedPose head = default;
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(trackingOrigin, 0, &head, 1);
        return head;
    }

    public CalibrationSnapshot ReadCalibration()
    {
        ((delegate* unmanaged<void>)Slot(setup, 1))(); // Refresh the working copy from the live room.
        Matrix34 origin = default;
        if (((delegate* unmanaged<Matrix34*, byte>)Slot(setup, 7))(&origin) == 0)
            throw new InvalidOperationException($"SteamVR did not provide a standing tracking origin (calibration {Calibration}).");
        var readBounds = (delegate* unmanaged<Vector3*, uint*, byte>)Slot(setup, 4);
        uint count = 0;
        // Some runtimes report an insufficient buffer while still returning the required count.
        bool sizeRead = readBounds(null, &count) != 0;
        if ((!sizeRead && count == 0) || count > 4096)
            throw new InvalidOperationException("SteamVR did not provide readable chaperone bounds.");
        var corners = new Vector3[count * 4];
        if (count != 0)
        {
            uint capacity = count;
            fixed (Vector3* points = corners)
                if (readBounds(points, &capacity) == 0 || capacity != count)
                    throw new InvalidOperationException("SteamVR chaperone bounds changed while reading.");
        }
        Matrix34 seated = default;
        bool hasSeatedOrigin = ((delegate* unmanaged<Matrix34*, byte>)Slot(setup, 6))(&seated) != 0;
        return new(origin, corners, hasSeatedOrigin ? seated : null);
    }

    public void CommitCalibration(CalibrationSnapshot snapshot)
    {
        SetWorkingCalibration(snapshot);
        if (((delegate* unmanaged<int, byte>)Slot(setup, 0))(1) == 0) // Live chaperone
            throw new InvalidOperationException("SteamVR rejected the play-space reset.");
    }

    public void ShowPlaySpacePreview(CalibrationSnapshot snapshot)
    {
        SetWorkingCalibration(snapshot);
        ((delegate* unmanaged<void>)Slot(setup, (int)ChaperoneSetupSlot.ShowWorkingSetPreview))();
    }

    public void HidePlaySpacePreview()
    {
        ((delegate* unmanaged<void>)Slot(setup, (int)ChaperoneSetupSlot.HideWorkingSetPreview))();
        ((delegate* unmanaged<void>)Slot(setup, 1))(); // RevertWorkingCopy
    }

    private void SetWorkingCalibration(CalibrationSnapshot snapshot)
    {
        Matrix34 origin = snapshot.Origin;
        ((delegate* unmanaged<Matrix34*, void>)Slot(setup, 12))(&origin);
        if (snapshot.SeatedOrigin is Matrix34 seated)
            ((delegate* unmanaged<Matrix34*, void>)Slot(setup, 11))(&seated);
        if (snapshot.Corners.Length > 0)
        {
            fixed (Vector3* points = snapshot.Corners)
                ((delegate* unmanaged<Vector3*, uint, void>)Slot(setup, 9))(points, (uint)snapshot.Corners.Length / 4);
        }
    }

    public void Dispose()
    {
        if (!initialized) return;
        HideNameKeyboard();
        if (dashboard != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(dashboard);
        dashboardTexture?.Dispose();
        if (dashboardIcon != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(dashboardIcon);
        if (marker != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(marker);
        if (laser != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(laser);
        foreach (var layer in upperGuides)
            if (layer.Handle != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(layer.Handle);
        foreach (ulong line in customLines) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(line);
        foreach (ulong dot in customDots) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(dot);
        foreach (ulong wallGrid in wallGrids.Concat(wallGridBack))
            if (wallGrid != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wallGrid);
        if (centerMarker != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(centerMarker);
        if (floorGrid != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(floorGrid);
        if (ceilingGrid != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(ceilingGrid);
        if (ceilingGridBack != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(ceilingGridBack);
        if (circleGuide != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(circleGuide);
        foreach (ulong panel in wristPanels) if (panel != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(panel);
        if (wristCursor != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristCursor);
        foreach (ulong highlight in wristHighlights) if (highlight != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(highlight);
        if (wristGrabOutline != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristGrabOutline);
        foreach (ulong outline in wristOutlines) if (outline != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(outline);
        VR_ShutdownInternal();
        initialized = false;
    }

    private static nint Interface(string name)
    {
        var pointer = VR_GetGenericInterface("FnTable:" + name, out var error);
        if (pointer == 0 || error != 0)
            throw new InvalidOperationException($"SteamVR interface {name} unavailable ({error}).");
        return pointer;
    }

    // Slots are from Valve's openvr_capi.h for the exact interface versions above.
    private static nint Slot(nint table, int slot) => ((nint*)table)[slot];

    internal enum ChaperoneSetupSlot
    {
        ShowWorkingSetPreview = 17,
        HideWorkingSetPreview = 18
    }

    private static void Check(int error, string operation)
    {
        if (error != 0) throw new InvalidOperationException($"{operation} failed (SteamVR error {error}).");
    }

    private unsafe delegate void StringCall(byte* text);

    private static void UseString(string text, StringCall call)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text + '\0');
        fixed (byte* pointer = bytes) call(pointer);
    }

    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint VR_InitInternal(out int error, int applicationType);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern void VR_ShutdownInternal();
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint VR_GetGenericInterface(string version, out int error);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint VR_GetVRInitErrorAsEnglishDescription(int error);
    [DllImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WaitNamedPipe(string pipe, uint timeoutMilliseconds);

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct ActionSet
    {
        [FieldOffset(0)] public ulong Handle;
        [FieldOffset(8)] public ulong RestrictedToDevice;
        [FieldOffset(28)] public int Priority;
    }

    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct AnalogAction
    {
        [FieldOffset(0)] public byte Active;
        [FieldOffset(16)] public float X;
    }

    [StructLayout(LayoutKind.Sequential, Size = 144)]
    private struct OriginInfo
    {
        public ulong Path;
        public uint Device;
    }

    [StructLayout(LayoutKind.Explicit, Size = 96)]
    private struct PoseAction
    {
        [FieldOffset(0)] public byte Active;
        [FieldOffset(16)] public TrackedPose Pose;
    }
}

[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct DigitalAction
{
    [FieldOffset(0)] public byte Active;
    [FieldOffset(8)] public ulong Origin;
    [FieldOffset(16)] public byte Pressed;
    [FieldOffset(17)] public byte Changed;
    public readonly bool Held => Active != 0 && Pressed != 0;
    public readonly bool JustPressed => Held && Changed != 0;
}

[StructLayout(LayoutKind.Explicit, Size = 80)]
internal struct TrackedPose
{
    [FieldOffset(0)] public Matrix34 Matrix;
    [FieldOffset(72)] public int TrackingResult;
    [FieldOffset(76)] public byte Valid;
    [FieldOffset(77)] public byte Connected;
    public readonly bool Tracked => Valid != 0 && Connected != 0 && TrackingResult == 200;
}
