// OpenVR device poses: head, controllers, trackers, runtime and device descriptions.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{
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


    public uint ControllerIndex(ulong origin)
    {
        OriginInfo info = default;
        if (origin == 0 || ((delegate* unmanaged<ulong, OriginInfo*, uint, int>)Slot(input, 26))
            (origin, &info, (uint)sizeof(OriginInfo)) != 0 || info.Path == 0) return uint.MaxValue;
        return info.Device;
    }

    /// <summary>Tracked device indexes of the left and right hand (uint.MaxValue when the hand has none).</summary>
    /// <remarks>By controller role (IVRSystem), like the rest of the project: ControllerIndex wants an origin handle from an action, not an input source handle.</remarks>
    public uint LeftHandIndex => RotationPivotIndex(DragPivot.LeftController);
    public uint RightHandIndex => RotationPivotIndex(DragPivot.RightController);

    /// <summary>The device is connected now (a controller that is switched off keeps its last stick value in the driver, so the caller reads it as centered).</summary>
    public bool IsDeviceConnected(uint index) => index < 64 && ((delegate* unmanaged<uint, byte>)Slot(system, 21))(index) != 0;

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
        // Reuse the last scan (2 native calls to check it still holds); rescan when it is stale or the device is gone.
        long now = AppClock.Ms;
        if (now >= nextTrackerScan || ordinal >= cachedTrackers.Length || !IsConnectedTracker(cachedTrackers[ordinal]))
        {
            cachedTrackers = ConnectedTrackers();
            nextTrackerScan = now + 1000;
        }
        return ordinal < cachedTrackers.Length ? cachedTrackers[ordinal] : 0;
    }

    private uint[] cachedTrackers = [];
    private long nextTrackerScan;

    private bool IsConnectedTracker(uint index) =>
        ((delegate* unmanaged<uint, int>)Slot(system, 20))(index) == 3 && ((delegate* unmanaged<uint, byte>)Slot(system, 21))(index) != 0;

    public uint[] ConnectedTrackers()
    {
        // IVRSystem_026: GetTrackedDeviceClass is slot 20 and IsTrackedDeviceConnected slot 21 (18 is GetTrackedDeviceIndexForControllerRole, 19 is GetControllerRoleForTrackedDeviceIndex).
        var deviceClass = (delegate* unmanaged<uint, int>)Slot(system, 20);
        var connected = (delegate* unmanaged<uint, byte>)Slot(system, 21);
        var trackers = new List<uint>();
        for (uint index = 1; index < 64; index++)
            if (deviceClass(index) == 3 && connected(index) != 0) trackers.Add(index);
        return trackers.ToArray();
    }

    /// <summary>Which device indexes are trackers (bit n = device n, never the headset). By class only: a known tracker that is off keeps its bit.</summary>
    public ulong TrackerMask() => TrackerMask(index => ((delegate* unmanaged<uint, int>)Slot(system, 20))(index));

    /// <summary>The rule of <see cref="TrackerMask()"/> over any device class source (3 = GenericTracker).</summary>
    internal static ulong TrackerMask(Func<uint, int> deviceClass)
    {
        ulong trackers = 0;
        for (uint index = 1; index < 64; index++)
            if (deviceClass(index) == 3) trackers |= 1UL << (int)index;
        return trackers;
    }

    /// <summary>The raw poses of the devices 0..<c>poses.Length - 1</c>, all of one instant (Swing's Kick to push).</summary>
    public void RawPoses(Span<TrackedPose> poses)
    {
        fixed (TrackedPose* first = poses)
            ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(2, 0, first, (uint)poses.Length);
    }

    /// <summary>The connected trackers with their place in <paramref name="poses"/> (all 64 of <see cref="RawPoses"/>), the type texts not filled in.</summary>
    public KickDevice[] ConnectedKickTrackers(ReadOnlySpan<TrackedPose> poses)
    {
        var indexes = ConnectedTrackers();
        var found = new KickDevice[indexes.Length];
        for (int i = 0; i < found.Length; i++)
        {
            ref readonly var pose = ref poses[(int)indexes[i]];
            found[i] = new(indexes[i], 3, "", pose.Tracked, pose.Matrix.Position);
        }
        return found;
    }

    /// <summary>Prop_ControllerType: SteamVR's tracker role is in it (vive_tracker_left_foot).</summary>
    public string ControllerType(uint index) => DeviceString(index, 7000);

    /// <summary>Display names ("model (serial)") of the connected trackers, in the same order as <see cref="ConnectedTrackers"/>.</summary>
    public string[] ConnectedTrackerNames() => ConnectedTrackers().Select(index =>
    {
        // Prop_ModelNumber_String 1001 (Prop_RenderModelName_String 1003 as fallback), Prop_SerialNumber_String 1002
        string model = DeviceString(index, 1001), serial = DeviceString(index, 1002);
        if (model.Length == 0) model = DeviceString(index, 1003);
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
}
