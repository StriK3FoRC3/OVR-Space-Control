// OpenVR interop core: fields, init, auto-launch, input registration, markers, dispose, P/Invoke helpers.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr : IDisposable
{
    public const int Standing = 1;
    private const string AppKey = "strik3.ovr_space_control";
    private static readonly string Assets = Path.Combine(AppContext.BaseDirectory, "SteamVR");
    private readonly nint system, input, overlay, chaperone, setup, applications;
    private ActionSet actionSet, turnSet;
    private ulong turnAction, turnTeleportAction, walkAction, leftHandSource, rightHandSource;
    private bool turnSetActive, turnSetCapture = true;
    private long nextBindingLabelRead;
    public ControllerBindingLabels BindingLabels { get; private set; }
    private ulong teleportAction, resetAction, boostAction, aimAction, marker, laser;
    private readonly ulong circleGuide;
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
        if (!SteamVrSession.Seen(false, server is not null, SteamVrSession.MonitorRunning)) throw new InvalidOperationException("Waiting for SteamVR.");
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
        walkAction = ReadHandle(2, "/actions/turn/in/walk");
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
        laserSentLength = laserSentThickness = float.NaN; // a new overlay has no size yet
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
            int error = ((delegate* unmanaged<byte*, byte*, ulong*, int>)Slot(overlay, 1))(key, name, &result);
            if (error != 0)
            {
                // A create that timed out may still have made the overlay (the next try meets "key in use"): look it up by its key (FindOverlay).
                ulong found = 0;
                if (((delegate* unmanaged<byte*, ulong*, int>)Slot(overlay, 0))(key, &found) != 0 || found == 0)
                    Check(error, "Create " + label);
                result = found;
            }
            handle = result;
        }));
        return handle;
    }

    /// <summary>Creates an overlay with its sort order (and the wrist opacity when <paramref name="fade"/>); destroys it again if a step fails, so no half-made overlay is kept.</summary>
    private ulong CreateOrderedOverlay(string suffix, string label, uint order, bool fade)
    {
        ulong handle = CreateAimOverlay(suffix, label);
        try
        {
            Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, 20))(handle, order), "Order " + label);
            if (fade) Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(handle, wristAlpha), "Fade " + label);
        }
        catch { DestroyOverlay(handle); throw; }
        return handle;
    }

    private void UploadAimTexture(ulong handle, byte[] pixels, uint width, uint height)
    {
        fixed (byte* data = pixels)
            Check(((delegate* unmanaged<ulong, byte*, uint, uint, uint, int>)Slot(overlay, 62))
                (handle, data, width, height, 4), "Upload aiming texture");
    }


    public void Dispose()
    {
        CloseFrameCounter();
        if (!initialized) return;
        HideNameKeyboard();
        if (dashboard != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(dashboard);
        dashboardTexture?.Dispose();
        wristPanelTexture?.Dispose();
        wristButtonTexture?.Dispose();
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
        if (surfaceGrid != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(surfaceGrid);
        if (surfaceGridBack != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(surfaceGridBack);
        if (circleGuide != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(circleGuide);
        foreach (ulong panel in wristPanels) if (panel != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(panel);
        if (wristCursor != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristCursor);
        foreach (ulong highlight in wristHighlights) if (highlight != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(highlight);
        if (wristGrabOutline != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristGrabOutline);
        if (wristButton != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(wristButton);
        DisposeWristInfoBar();
        DisposeSwingRope();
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
        [FieldOffset(20)] public float Y;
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
