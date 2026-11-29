using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text.Json;

internal sealed class RotationDriver : IDisposable
{
    private const string DefaultChannelName = @"Local\OVRSpaceControl.Poses.v17";
    private readonly string channelName;
    private MemoryMappedFile? mapping;
    private MemoryMappedViewAccessor? view;
    private long nextPoll;
    private bool holding, hasSmoothing;
    private int viewSize;
    public bool Holding => holding;

    /// <param name="channelName">Only the self-tests use another one (a stand-in for the driver's shared block).</param>
    public RotationDriver(string channelName = DefaultChannelName) => this.channelName = channelName;
    public bool RequiresDisplayCorrection => view?.ReadInt32(160) == 1;
    public bool Ready => view is not null && (!RequiresDisplayCorrection ||
        (view.ReadInt32(16) != 0 && unchecked((uint)(Environment.TickCount - view.ReadInt32(16))) < 1000));
    public bool Registered { get; private set; }
    public string? InstallMessage { get; private set; }
    public bool Busy { get; private set; }
    private static string Folder => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "SteamVR", "driver"));
    private static string RegistryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "openvr", "openvrpaths.vrpath");

    public void Poll()
    {
        long now = Environment.TickCount64;
        if (now < nextPoll) return;
        nextPoll = now + (Ready ? 200 : 1000);
        if (view is null)
        {
            try
            {
                mapping = MemoryMappedFile.OpenExisting(channelName, MemoryMappedFileRights.ReadWrite);
                // The stick block (offset 412), the flip block (offset 376), the diagnostics block (offset 196) and the flight smoothing word
                // (offset 192) only exist in newer drivers; an older one maps just 412, 376, 196 or 192 bytes.
                foreach (int size in ViewSizes)
                {
                    try { view = mapping.CreateViewAccessor(0, size); viewSize = size; break; }
                    catch (Exception ex) when (size != 192 && ex is UnauthorizedAccessException or ArgumentException or IOException) { }
                }
                hasSmoothing = viewSize >= 196;
                view!.Write(4, 0);
                // A flip or stick inversion left behind by an app that crashed is not carried into this session.
                if (SupportsFlip) SetFlip(SpaceFlip.None);
                SetStickInvert(false);
                if (DebugLog.Enabled) DebugLog.Write("Driver", $"Channel {channelName} opened: view {viewSize} bytes, driver pid {view.ReadInt32(0)}, {(ReadDiagnostics() is null ? DiagnosticsUnavailable : "diagnostics available")}, {(SupportsFlip ? "space flip available" : "no space flip (old driver, restart SteamVR)")}");
            }
            catch (FileNotFoundException) { return; }
            catch (UnauthorizedAccessException) { Dispose(); return; }
        }
        if (view.ReadInt32(0) == 0 || unchecked((uint)(Environment.TickCount - view.ReadInt32(12))) > 2500) { Dispose(); return; }
        if (RequiresDisplayCorrection && !Ready) Finish(false);
        view.Write(8, Environment.TickCount);
    }

    public const string DiagnosticsUnavailable = "diagnostics unavailable (old driver, restart SteamVR)";
    private const int DiagnosticsSize = 376, FlipVersionOffset = 376, FlipSize = 412, StickOffset = 412, StickSize = 420;
    private static readonly int[] ViewSizes = [StickSize, FlipSize, DiagnosticsSize, 196, 192];
    public bool Connected => view is not null;
    public int ViewSize => viewSize;
    public int ServerPid => view?.ReadInt32(0) ?? 0;
    public int Command => view?.ReadInt32(4) ?? 0;
    public string Channel => channelName;

    /// <summary>The driver can turn the whole tracked space (Australian mode). False for a driver from before the flip block: it has to be reinstalled, then SteamVR restarted.</summary>
    public bool SupportsFlip => view is not null && viewSize >= FlipSize && view.ReadInt32(FlipVersionOffset) >= 1;

    /// <summary>Asks the driver to apply this turn of the tracked space on top of every pose (identity = none). Only while the app's heartbeat is alive, so a crash never leaves SteamVR upside down.</summary>
    public void SetFlip(SpaceFlip flip)
    {
        if (!SupportsFlip) return;
        int seq = view!.ReadInt32(FlipVersionOffset + 4) & ~1;
        view.Write(FlipVersionOffset + 4, seq + 1);
        Thread.MemoryBarrier();
        view.Write(FlipVersionOffset + 8, flip.Translation.X); view.Write(FlipVersionOffset + 12, flip.Translation.Y); view.Write(FlipVersionOffset + 16, flip.Translation.Z);
        view.Write(FlipVersionOffset + 20, flip.Rotation.X); view.Write(FlipVersionOffset + 24, flip.Rotation.Y);
        view.Write(FlipVersionOffset + 28, flip.Rotation.Z); view.Write(FlipVersionOffset + 32, flip.Rotation.W);
        Thread.MemoryBarrier();
        view.Write(FlipVersionOffset + 4, seq + 2);
    }

    /// <summary>The driver can negate the thumbsticks' left/right axes for every app (Australian mode's "Invert left/right"). False for a driver from before the stick block.</summary>
    public bool SupportsStickInvert => view is not null && viewSize >= StickSize && view.ReadInt32(FlipVersionOffset) >= 2;

    /// <summary>Whether the driver was last asked to negate the thumbsticks' left/right axes. It only does so while this app's heartbeat is alive.</summary>
    public bool StickInverted => SupportsStickInvert && view!.ReadInt32(StickOffset) != 0;

    /// <summary>How many thumbstick left/right axes the driver has seen being created (0 means it can not invert anything yet).</summary>
    public int StickHandles => SupportsStickInvert ? view!.ReadInt32(StickOffset + 4) : 0;

    public void SetStickInvert(bool on)
    {
        if (SupportsStickInvert) view!.Write(StickOffset, on ? 1 : 0);
    }

    /// <summary>The flip the driver was last given (identity when none).</summary>
    public SpaceFlip ReadFlip()
    {
        if (!SupportsFlip) return SpaceFlip.None;
        int sequence = view!.ReadInt32(FlipVersionOffset + 4);
        if (sequence == 0 || (sequence & 1) != 0) return SpaceFlip.None;
        return new(new(view.ReadSingle(FlipVersionOffset + 8), view.ReadSingle(FlipVersionOffset + 12), view.ReadSingle(FlipVersionOffset + 16)),
            new(view.ReadSingle(FlipVersionOffset + 20), view.ReadSingle(FlipVersionOffset + 24), view.ReadSingle(FlipVersionOffset + 28), view.ReadSingle(FlipVersionOffset + 32)));
    }
    /// <summary>Milliseconds since the driver last corrected an eye pose, or null if it never has.</summary>
    public long? DisplayFrameAgeMs => view is not null && view.ReadInt32(16) is int frame and not 0 ? unchecked((uint)(Environment.TickCount - frame)) : null;

    /// <summary>The driver's diagnostics block, or null for a driver that predates it.</summary>
    public DriverDiagnostics? ReadDiagnostics()
    {
        if (view is null || viewSize < DiagnosticsSize || view.ReadInt32(196) < 1) return null;
        return new(view.ReadInt32(196), view.ReadInt32(200), view.ReadInt32(204), view.ReadInt32(208) != 0, view.ReadInt32(212), view.ReadInt32(216),
            view.ReadInt32(220), view.ReadInt32(224), view.ReadInt32(228), ReadText(232, 64), ReadText(296, 64), LogExport.MaskSerial(ReadText(360, 16)));
    }

    /// <summary>A fixed-size text field of the shared block; anything but printable ASCII (garbage, line breaks) becomes '?'.</summary>
    private string ReadText(int offset, int length)
    {
        var bytes = new byte[length];
        view!.ReadArray(offset, bytes, 0, length);
        int end = Array.IndexOf(bytes, (byte)0);
        var text = new char[end < 0 ? length : end];
        for (int i = 0; i < text.Length; i++) text[i] = bytes[i] is >= 0x20 and < 0x7f ? (char)bytes[i] : '?';
        return new string(text);
    }

    public (System.Numerics.Vector3 Translation, System.Numerics.Quaternion Rotation) ReadOffset()
    {
        if (view is null) return (default, System.Numerics.Quaternion.Identity);
        int sequence = view.ReadInt32(60);
        if (sequence == 0 || (sequence & 1) != 0) return (default, System.Numerics.Quaternion.Identity);
        Thread.MemoryBarrier();
        System.Numerics.Vector3 translation = new(view.ReadSingle(64), view.ReadSingle(68), view.ReadSingle(72));
        System.Numerics.Quaternion rotation = new(view.ReadSingle(76), view.ReadSingle(80), view.ReadSingle(84), view.ReadSingle(88));
        Thread.MemoryBarrier();
        if (sequence == view.ReadInt32(60) && float.IsFinite(rotation.LengthSquared()) && rotation.LengthSquared() > .5f &&
            float.IsFinite(translation.LengthSquared()))
            return (translation, rotation);
        return (default, System.Numerics.Quaternion.Identity);
    }
    public void Hold(uint device, int quarterSteps, int accelerationSteps, uint pivotDevice, int brakeStrength, bool rotationOnly = false, bool planeSteering = false, int smoothing = 0)
    {
        if (device is 0 or >= 64) { Finish(false); return; }
        view?.Write(8, Environment.TickCount);
        view?.Write(20, accelerationSteps);
        if (hasSmoothing) view?.Write(192, Math.Clamp(smoothing, 0, 100));
        SetBrake(brakeStrength);
        view?.Write(164, pivotDevice < 64 ? (int)pivotDevice + 1 : 0);
        view?.Write(4, 16 + (int)device + 64 * (quarterSteps - 1) + (rotationOnly ? (planeSteering ? 65536 : 32768) : 0));
        holding = true;
    }

    public void SetReplayOrientation(System.Numerics.Quaternion target)
    {
        if (view is null) return;
        int seq = view.ReadInt32(172) & ~1;
        view.Write(172, seq + 1);
        Thread.MemoryBarrier();
        view.Write(176, target.X); view.Write(180, target.Y);
        view.Write(184, target.Z); view.Write(188, target.W);
        Thread.MemoryBarrier();
        view.Write(172, seq + 2);
        view.Write(4, 4);
    }

    public void StopMotion() { if (view is not null && view.ReadInt32(4) != 0) view.Write(4, 3); holding = false; }

    public void Finish(bool cancel, int resistance = 100, int spinResistance = 100, Matrix34? floor = null, float floorOffsetMeters = 0, int gravity = 0, bool bounce = false, float ceiling = 0, IReadOnlyList<DragWall>? walls = null)
    {
        if (holding && view is not null)
        {
            view.Write(24, spinResistance);
            if (floor is Matrix34 origin)
            {
                var up = origin.Rotate(System.Numerics.Vector3.UnitY);
                view.Write(32, up.X); view.Write(36, up.Y); view.Write(40, up.Z);
                view.Write(44, System.Numerics.Vector3.Dot(up, origin.Position));
            }
            view.Write(28, floor.HasValue && bounce ? 1 : 0);
            view.Write(48, floor.HasValue ? gravity : 0);
            view.Write(52, floorOffsetMeters);
            view.Write(56, floor.HasValue ? ceiling : 0);
            int wallCount = floor.HasValue && walls is not null ? Math.Min(4, walls.Count) : 0;
            for (int index = 0; index < wallCount; index++)
            {
                var wall = walls![index];
                var wallOrigin = floor!.Value;
                var normal = wallOrigin.Rotate(wall.Normal);
                var center = wallOrigin.Position + wallOrigin.Rotate(wall.Center);
                int offset = 96 + index * 16;
                view.Write(offset, normal.X);
                view.Write(offset + 4, normal.Y);
                view.Write(offset + 8, normal.Z);
                view.Write(offset + 12, System.Numerics.Vector3.Dot(normal, center));
            }
            view.Write(92, wallCount);
            view.Write(4, cancel ? 3 : resistance >= 100 && spinResistance >= 100 && gravity == 0 && ceiling == 0 && !bounce ? 2 : -1 - resistance);
        }
        holding = false;
    }

    private void SetBrake(int strength) => view?.Write(168, strength);

    public void Reset()
    {
        SetBrake(0);
        view?.Write(4, 0);
        holding = false;
    }

    public void Dispose()
    {
        if (view is not null) DebugLog.Write("Driver", "Channel closed");
        SetFlip(SpaceFlip.None);
        SetStickInvert(false);
        Reset();
        view?.Dispose();
        view = null;
        mapping?.Dispose();
        mapping = null;
    }

    private const string DriverName = "OVRSpaceControl";
    private const string MisspelledDriverName = "OVRSpaceControll";
    private const string LegacyDriverName = "spaceteleporter";
    private const string PreviousDriverName = "SpaceTeleporterPlus";

    private static string[] RegisteredFolders(JsonElement registry) =>
        registry.TryGetProperty("external_drivers", out var drivers) && drivers.ValueKind == JsonValueKind.Array
            ? drivers.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.String)
                .Select(entry => entry.GetString()!).Where(IsTeleporterFolder).ToArray()
            : [];

    private static bool IsTeleporterFolder(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        if (Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).Equals(Folder, StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(path, "driver.vrdrivermanifest")));
            return manifest.RootElement.ValueKind == JsonValueKind.Object &&
                manifest.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                (string.Equals(name.GetString(), DriverName, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name.GetString(), MisspelledDriverName, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name.GetString(), LegacyDriverName, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name.GetString(), PreviousDriverName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public void ReadRegistration()
    {
        if (!File.Exists(RegistryPath)) { Registered = false; return; }
        try
        {
            using var registry = JsonDocument.Parse(File.ReadAllText(RegistryPath));
            Registered = RegisteredFolders(registry.RootElement).Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            InstallMessage = $"Could not read SteamVR driver registrations. {ex.Message}";
        }
    }

    /// <summary>Folders SteamVR lists for this driver (the app's own copy and any older one).</summary>
    public static string[] RegisteredDriverFolders()
    {
        try
        {
            using var registry = JsonDocument.Parse(File.ReadAllText(RegistryPath));
            return RegisteredFolders(registry.RootElement);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public async Task ChangeRegistration(bool remove, bool firstLaunch = false)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            using var registry = JsonDocument.Parse(File.ReadAllText(RegistryPath));
            string[] registeredFolders = RegisteredFolders(registry.RootElement);
            if (firstLaunch && registeredFolders.Length == 1 && string.Equals(Path.TrimEndingDirectorySeparator(registeredFolders[0]), Folder, StringComparison.OrdinalIgnoreCase))
            {
                Registered = true;
                return;
            }
            if (!remove && !File.Exists(Path.Combine(Folder, "bin", "win64", $"driver_{DriverName}.dll")))
                throw new IOException("The bundled OVR Space Control driver is missing.");
            var utility = registry.RootElement.GetProperty("runtime").EnumerateArray()
                .Select(entry => Path.Combine(entry.GetString()!, "bin", "win64", "vrpathreg.exe")).FirstOrDefault(File.Exists)
                ?? throw new IOException("Start SteamVR once so its registration tool can be located.");
            var operations = registeredFolders.Select(path => (Command: "removedriver", Path: path)).ToList();
            if (!remove) operations.Add(("adddriver", Folder));
            foreach (var operation in operations)
            {
                var info = new ProcessStartInfo(utility) { UseShellExecute = false, CreateNoWindow = true };
                info.ArgumentList.Add(operation.Command);
                info.ArgumentList.Add(operation.Path);
                using var process = Process.Start(info) ?? throw new IOException("Could not start vrpathreg.");
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                    throw new IOException(remove ? "SteamVR could not remove the driver registration." :
                        "SteamVR could not register the driver.");
            }
            ReadRegistration();
            if (Registered == remove)
                throw new IOException(remove ? "SteamVR still lists the driver as registered." :
                    "SteamVR did not list the driver after installation.");
            Reset();
            InstallMessage = remove ? "Driver removed. Restart SteamVR." : "Driver installed. Restart SteamVR.";
            DebugLog.Write("Driver", InstallMessage);
        }
        catch (Exception ex) { ReadRegistration(); InstallMessage = ex.Message; DebugLog.Error($"Driver {(remove ? "uninstall" : "install")} failed", ex); }
        finally { Busy = false; }
    }
}

/// <summary>The driver's diagnostics block (see Channel in NativeDriver/Driver.cpp).</summary>
internal readonly record struct DriverDiagnostics(int Version, int PoseHookMask, int AddHookMask, bool DisplayHook, int HmdPoseUpdates, int OtherPoseUpdates,
    int DisplaySubmits, int DisplayCorrected, int DisplayMatched, string HmdModule, string DisplayModule, string SerialPrefix)
{
    public bool StreamingDisplay => DisplayModule.StartsWith("driver_vrlink", StringComparison.OrdinalIgnoreCase) ||
        DisplayModule.StartsWith("driver_oculus", StringComparison.OrdinalIgnoreCase);
    public override string ToString() => $"v{Version} poseHooks=0x{PoseHookMask:X} addHooks=0x{AddHookMask:X} displayHook={DisplayHook} hmdPoses={HmdPoseUpdates} otherPoses={OtherPoseUpdates} " +
        $"displaySubmits={DisplaySubmits} displayMatched={DisplayMatched} displayCorrected={DisplayCorrected} hmdModule={Quote(HmdModule)} displayModule={Quote(DisplayModule)} hmdSerial={Quote(SerialPrefix)}";
    private static string Quote(string text) => text.Length == 0 ? "(none)" : text;
}
