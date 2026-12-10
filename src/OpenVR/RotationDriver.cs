// RotationDriver (driver install/registration, pose channel, flight and stick lock blocks) and DriverDiagnostics.
using System.Diagnostics;
using System.Numerics;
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
    private int viewSize, lastServerPid;
    public bool Holding => holding;

    /// <param name="channelName">Only the self-tests use another one (a stand-in for the driver's shared block).</param>
    public RotationDriver(string channelName = DefaultChannelName) => this.channelName = channelName;
    public bool RequiresDisplayCorrection => view?.ReadInt32(160) == 1;
    public bool Ready => view is not null && (!RequiresDisplayCorrection || DisplayFrameFresh());
    /// <summary>The driver's display frame stamp is under 1 s old. The stamp is read before the tick count and the age is signed: a stamp the driver wrote a moment later is fresh, not far in the past.</summary>
    private bool DisplayFrameFresh()
    {
        int stamp = view!.ReadInt32(16);
        int age = unchecked(Environment.TickCount - stamp);
        return stamp != 0 && age < 1000 && age >= -1000;
    }
    public bool Registered { get; private set; }
    /// <summary>SteamVR lists this driver, but from another folder (an older copy), so that copy loads.</summary>
    public bool RegisteredElsewhere { get; private set; }
    /// <summary>Connected, but the driver lacks blocks this app uses (an older driver DLL is loaded).</summary>
    public bool Outdated => Ready && !(SupportsFlightGlide && SupportsFlip && (SupportsStickBlock || StickHooksFailed));
    /// <summary>A current driver whose optional stick hooks did not install: it stamps the liveness frame (offset 524) but leaves flipVersion at 1 and stickLockVersion at 0. That is not an old driver; the app uses its own stick fallback.</summary>
    private bool StickHooksFailed => view is not null && viewSize >= AliveSize && view.ReadInt32(AliveOffset) != 0 && view.ReadInt32(FlipVersionOffset) == 1;
    /// <summary>Settings page note for these two states (shown when there is no install message).</summary>
    public string? StateNote => RegisteredElsewhere ? "Driver registered from another folder. Press Repair driver, then restart SteamVR." :
        Outdated ? "Driver is older than the app. Restart SteamVR (Repair driver if it stays)." : null;
    public string? InstallMessage { get; private set; }
    public bool Busy { get; private set; }
    private static string Folder => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "SteamVR", "driver"));
    private static string RegistryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "openvr", "openvrpaths.vrpath");

    /// <summary>Polls now, whatever the poll interval (the self-tests step through connecting and losing the driver).</summary>
    internal void PollNow() { nextPoll = 0; Poll(); }

    public void Poll()
    {
        long now = Environment.TickCount64;
        if (now < nextPoll)
        {
            // Only the connect retry and the checks are throttled; the heartbeat must not age while the driver is not Ready.
            view?.Write(8, Environment.TickCount);
            return;
        }
        nextPoll = now + (Ready ? 200 : 1000);
        if (view is null)
        {
            try
            {
                mapping = MemoryMappedFile.OpenExisting(channelName, MemoryMappedFileRights.ReadWrite);
                // The stick lock block (offset 528, view 636), the liveness stamp (offset 524, view 528), the flight block (offset 420), the stick block (offset 412), the flip block (offset 376), the diagnostics block (offset 196) and the
                // flight smoothing word (offset 192) only exist in newer drivers; an older one maps just 528, 524, 480, 420, 412, 376, 196 or 192 bytes.
                foreach (int size in ViewSizes)
                {
                    try { view = mapping.CreateViewAccessor(0, size); viewSize = size; break; }
                    catch (Exception ex) when (size != 192 && ex is UnauthorizedAccessException or ArgumentException or IOException) { }
                }
                hasSmoothing = viewSize >= 196;
                // Same server pid as the last open: the channel is only reopened, so the 3D drag, flight offset, flip and stick inversion stay in the driver as they are.
                // A different pid, or a first open, clears the command, the flip, the stick inversion and the flight.
                int serverPid = view!.ReadInt32(0);
                bool sameDriver = serverPid != 0 && serverPid == lastServerPid;
                lastServerPid = serverPid;
                if (!sameDriver)
                {
                    view.Write(4, 0);
                    // A flip or stick inversion left behind by an app that crashed is not carried into this session.
                    if (SupportsFlip) SetFlip(SpaceFlip.None);
                    SetStickInvert(false);
                    StopFlight(force: true);
                }
                // A hold (16 or more) left in the driver is not owned by anyone now: the app let go of it in the gap and its release paths do nothing while it is not holding, so
                // the world would follow the controller until Action is pressed again. Command 2 lets go and keeps the offset. A glide (below 0) and the flip stay as they are.
                else if (view.ReadInt32(4) >= 16) view.Write(4, 2);
                // On every open, also the same driver: a stick block left in the channel would be honoured at once (the heartbeat is written right below) and keep the game's sticks dead until the app's next tick.
                SetStickBlock(false);
                if (DebugLog.Enabled) DebugLog.Write("Driver", $"Channel {channelName} opened{(sameDriver ? " again (same driver, offset kept)" : "")}: view {viewSize} bytes, driver pid {view.ReadInt32(0)}, {(ReadDiagnostics() is null ? DiagnosticsUnavailable : "diagnostics available")}, {(SupportsFlip ? "space flip available" : "no space flip (old driver, restart SteamVR)")}, {(SupportsFlight ? "flight motion in the driver" : "flight motion in the app (old driver, restart SteamVR)")}");
            }
            catch (FileNotFoundException) { return; }
            catch (UnauthorizedAccessException) { Close(reset: false); return; }
        }
        if (view.ReadInt32(0) == 0) { lastServerPid = 0; Close(reset: false); return; } // the driver was unloaded: SteamVR is shutting down, nothing is left to reset
        if (!DriverAlive) { Close(reset: false); return; }
        if (RequiresDisplayCorrection && !Ready) Finish(false);
        view.Write(8, Environment.TickCount);
    }

    /// <summary>
    /// The driver is running its server frames. The driver stamps offset 524 on every frame whether or not a headset is tracked; an older driver never writes it (0), and the
    /// stamp of the last valid headset pose (offset 12) stands in for it. A headset taken off or an untracked one must not look like a dead driver, or the app would let go of the offset.
    /// </summary>
    private bool DriverAlive
    {
        get
        {
            int stamp = viewSize >= AliveSize ? view!.ReadInt32(AliveOffset) : 0;
            if (stamp == 0) stamp = view!.ReadInt32(12);
            int age = unchecked(Environment.TickCount - stamp);
            return age <= 2500 && age >= -1000;
        }
    }

    public const string DiagnosticsUnavailable = "diagnostics unavailable (old driver, restart SteamVR)";
    private const int DiagnosticsSize = 376, FlipVersionOffset = 376, FlipSize = 412, StickOffset = 412, StickSize = 420, FlightOffset = 420, FlightSize = 480, FlightGlideSize = 524, AliveOffset = 524, AliveSize = 528,
        StickLockOffset = 528, StickLockSize = 636, StickRawEntries = 8, StickRawEntrySize = 12;
    private static readonly int[] ViewSizes = [StickLockSize, AliveSize,FlightGlideSize, FlightSize, StickSize, FlipSize, DiagnosticsSize, 196, 192];
    public bool Connected => view is not null;
    public int ViewSize => viewSize;
    public int ServerPid => view?.ReadInt32(0) ?? 0;
    public int Command => view?.ReadInt32(4) ?? 0;
    /// <summary>The glide gravity (percent) the channel holds, the field <see cref="Finish"/> writes at offset 48; 0 without a view. Only meaningful while <see cref="Command"/> is below 0 (Finish rewrites it before every negative command).</summary>
    public int GlideGravity => view?.ReadInt32(48) ?? 0;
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

    /// <summary>The driver can hold the thumbsticks at center for every app and report their real values (the stick lock block, offset 528). False for an older driver: the app then captures the sticks through SteamVR's action priority.</summary>
    public bool SupportsStickBlock => view is not null && viewSize >= StickLockSize && view.ReadInt32(StickLockOffset) >= 1;

    /// <summary>Whether the driver was last asked to hold the sticks. It only does so while this app's heartbeat is alive.</summary>
    public bool StickBlocked => SupportsStickBlock && view!.ReadInt32(StickLockOffset + 4) != 0;

    public void SetStickBlock(bool on)
    {
        if (SupportsStickBlock) view!.Write(StickLockOffset + 4, on ? 1 : 0);
    }

    /// <summary>
    /// The thumbstick of one tracked device as the apps would get it without the block (the driver's copy, odd/even sequence like the offset). False when the driver has no
    /// entry for the device or no consistent copy turned up.
    /// </summary>
    public bool TryReadStick(uint deviceIndex, out Vector2 stick)
    {
        stick = default;
        if (!SupportsStickBlock || deviceIndex >= 64) return false;
        const int sequenceOffset = StickLockOffset + 8, entries = StickLockOffset + 12;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int sequence = view!.ReadInt32(sequenceOffset);
            if ((sequence & 1) != 0) { Thread.SpinWait(100); continue; }
            Thread.MemoryBarrier();
            bool found = false;
            Vector2 value = default;
            for (int i = 0; i < StickRawEntries && !found; i++)
            {
                int at = entries + i * StickRawEntrySize;
                if (view.ReadInt32(at) != (int)deviceIndex + 1) continue;
                value = new(view.ReadSingle(at + 4), view.ReadSingle(at + 8));
                found = true;
            }
            Thread.MemoryBarrier();
            if (sequence != view.ReadInt32(sequenceOffset)) continue;
            if (!found || !float.IsFinite(value.LengthSquared())) return false;
            stick = value;
            return true;
        }
        return false;
    }

    /// <summary>The driver integrates Flight Mode's motion itself, on every pose with its own clock (see <see cref="SetFlight"/>). False for a driver from before the flight block: the app moves the play space instead.</summary>
    public bool SupportsFlight => view is not null && viewSize >= FlightSize && view.ReadInt32(FlightOffset) >= 1;

    /// <summary>
    /// The driver also keeps the speed, turn and fall itself between updates (decay toward a target speed, gravity and a floor to land on): see <see cref="FlightMotion"/>.
    /// False for a driver with only the plain flight block (the app then steps decays and glides itself, as before).
    /// </summary>
    public bool SupportsFlightGlide => view is not null && viewSize >= FlightGlideSize && view.ReadInt32(FlightOffset) >= 2;

    private bool flightWritten;
    // Flight block (offset 420): version, sequence, stamp, pivot, velocity xyz, turn axis xyz, turn rate; then the driver's offset sequence and offset xyz;
    // floor axis xyz, limit, on (offset 480); epoch, target speed, decay, turn decay, fall, gravity (offset 500).
    private const int FlightMaxSpeed = 1000, FlightMaxTurn = 50;

    /// <summary>
    /// What Flight Mode asks of the driver. <see cref="Velocity"/> is the velocity now (m/s, in the frame the apps see) and <see cref="TurnRate"/> (rad/s) turns about
    /// <see cref="TurnAxis"/> through the device <see cref="PivotDevice"/>. With <see cref="Decay"/> above 0 the driver itself decays the speed toward
    /// <see cref="TargetSpeed"/> at that rate (1/s), <see cref="TurnDecay"/> does the same to the turn; <see cref="Gravity"/> (m/s^2 along <see cref="FloorAxis"/>) speeds
    /// the fall <see cref="Fall"/> (m/s along it) and <see cref="Floor"/> keeps the movement flight has added from going below <see cref="FloorLimit"/> along that axis.
    /// The driver takes the speed, turn and fall from here only when <see cref="Epoch"/> changes (or the matching decay is 0): a late update continues the motion.
    /// </summary>
    internal readonly record struct FlightMotion(Vector3 Velocity, float TurnRate, Vector3 TurnAxis, uint PivotDevice, int Epoch = 0, float TargetSpeed = 0, float Decay = 0,
        float TurnDecay = 0, float Fall = 0, float Gravity = 0, bool Floor = false, Vector3 FloorAxis = default, float FloorLimit = 0);

    /// <summary>
    /// Flight Mode's motion for the driver: it moves the whole tracked space and turns it on every pose, until it is told to stop; an app that stops updating
    /// (stalled) fades it out after 250 ms. The offset stays in the driver (like 3D Space Drag's) until Reset.
    /// </summary>
    public void SetFlight(Vector3 velocity, float turnRate, Vector3 turnAxis, uint pivotDevice) => SetFlight(new FlightMotion(velocity, turnRate, turnAxis, pivotDevice));

    internal void SetFlight(FlightMotion motion)
    {
        if (!SupportsFlight) return;
        static bool Finite(float value) => float.IsFinite(value);
        var velocity = motion.Velocity;
        if (!Finite(velocity.LengthSquared())) velocity = Vector3.Zero;
        else if (velocity.Length() > FlightMaxSpeed) velocity = Vector3.Normalize(velocity) * FlightMaxSpeed; // the driver caps flight here too
        var turnAxis = motion.TurnAxis;
        float turnRate = motion.TurnRate;
        if (!Finite(turnRate) || !Finite(turnAxis.LengthSquared()) || turnAxis.LengthSquared() < .25f) { turnRate = 0; turnAxis = Vector3.Zero; }
        else turnAxis = Vector3.Normalize(turnAxis);
        // A command of 0 clears the driver's offset on every pose, so flight asks for the one that just keeps it.
        if (view!.ReadInt32(4) == 0) view.Write(4, 2);
        bool floor = motion.Floor && SupportsFlightGlide && Finite(motion.FloorAxis.LengthSquared()) && motion.FloorAxis.LengthSquared() > .25f && Finite(motion.FloorLimit);
        var glide = SupportsFlightGlide
            ? motion with
            {
                TargetSpeed = Finite(motion.TargetSpeed) ? Math.Clamp(motion.TargetSpeed, 0, FlightMaxSpeed) : 0,
                Decay = Finite(motion.Decay) ? Math.Clamp(motion.Decay, 0, 50) : 0,
                TurnDecay = Finite(motion.TurnDecay) ? Math.Clamp(motion.TurnDecay, 0, 50) : 0,
                Fall = Finite(motion.Fall) ? Math.Clamp(motion.Fall, -FlightMaxSpeed, FlightMaxSpeed) : 0,
                Gravity = floor && Finite(motion.Gravity) ? Math.Clamp(motion.Gravity, -200, 200) : 0,
                Floor = floor,
                FloorAxis = floor ? Vector3.Normalize(motion.FloorAxis) : Vector3.Zero,
                FloorLimit = floor ? motion.FloorLimit : 0
            }
            : default;
        WriteFlight(velocity, Math.Clamp(turnRate, -FlightMaxTurn, FlightMaxTurn), turnAxis, motion.PivotDevice < 64 ? (int)motion.PivotDevice + 1 : 0, glide);
        flightWritten = true;
    }

    /// <summary>Stops the driver's flight motion (idempotent; <paramref name="force"/> also clears what a crashed app left behind).</summary>
    public void StopFlight(bool force = false)
    {
        if (!SupportsFlight || !flightWritten && !force) return;
        WriteFlight(Vector3.Zero, 0, Vector3.Zero, 0, default);
        flightWritten = false;
    }

    private void WriteFlight(Vector3 velocity, float turnRate, Vector3 turnAxis, int pivot, FlightMotion glide)
    {
        int seq = view!.ReadInt32(FlightOffset + 4) & ~1;
        view.Write(FlightOffset + 4, seq + 1);
        Thread.MemoryBarrier();
        view.Write(FlightOffset + 8, Environment.TickCount);
        view.Write(FlightOffset + 12, pivot);
        view.Write(FlightOffset + 16, velocity.X); view.Write(FlightOffset + 20, velocity.Y); view.Write(FlightOffset + 24, velocity.Z);
        view.Write(FlightOffset + 28, turnAxis.X); view.Write(FlightOffset + 32, turnAxis.Y); view.Write(FlightOffset + 36, turnAxis.Z);
        view.Write(FlightOffset + 40, turnRate);
        if (viewSize >= FlightGlideSize)
        {
            view.Write(FlightOffset + 60, glide.FloorAxis.X); view.Write(FlightOffset + 64, glide.FloorAxis.Y); view.Write(FlightOffset + 68, glide.FloorAxis.Z);
            view.Write(FlightOffset + 72, glide.FloorLimit); view.Write(FlightOffset + 76, glide.Floor ? 1 : 0);
            view.Write(FlightOffset + 80, glide.Epoch);
            view.Write(FlightOffset + 84, glide.TargetSpeed); view.Write(FlightOffset + 88, glide.Decay); view.Write(FlightOffset + 92, glide.TurnDecay);
            view.Write(FlightOffset + 96, glide.Fall); view.Write(FlightOffset + 100, glide.Gravity);
        }
        Thread.MemoryBarrier();
        view.Write(FlightOffset + 4, seq + 2);
    }

    /// <summary>The translation the driver's flight motion has added so far, in the frame the apps see (zero without it, and after Reset).</summary>
    public Vector3 ReadFlightOffset()
    {
        if (!SupportsFlight) return default;
        if (TryReadFlightOffset(out var offset, out _)) return lastFlightOffset = offset;
        // A read that met the driver mid-write is no zero offset: the last good one stands (zero only when the driver never wrote one).
        if (FlightOffsetSequence == 0) lastFlightOffset = default;
        return lastFlightOffset;
    }
    private Vector3 lastFlightOffset;

    /// <summary>The driver's own counter of its flight offset (0 = it never wrote one, and 0 for a driver without the flight block). It moves on every headset pose it handles.</summary>
    public int FlightOffsetSequence => SupportsFlight ? view!.ReadInt32(FlightOffset + 44) : 0;

    /// <summary>
    /// The flight offset with the counter it was written under, read like <see cref="ReadOffset(out bool)"/>: a copy the driver is writing (odd counter) is read again.
    /// False (and a zero vector that is no data) when the driver has no flight block, never wrote one (counter 0), no consistent copy turned up or the values are not finite.
    /// </summary>
    public bool TryReadFlightOffset(out Vector3 offset, out int sequence)
    {
        offset = default;
        sequence = 0;
        if (!SupportsFlight) return false;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int first = view!.ReadInt32(FlightOffset + 44);
            if (first == 0) return false;
            if ((first & 1) != 0) { Thread.SpinWait(100); continue; }
            Thread.MemoryBarrier();
            Vector3 value = new(view.ReadSingle(FlightOffset + 48), view.ReadSingle(FlightOffset + 52), view.ReadSingle(FlightOffset + 56));
            Thread.MemoryBarrier();
            if (first != view.ReadInt32(FlightOffset + 44)) continue;
            if (!float.IsFinite(value.LengthSquared())) return false;
            (offset, sequence) = (value, first);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Idle Bobbing's motion for the driver: a plain velocity (no turn, decay, fall or floor) through the same flight block as Flight Mode. <paramref name="epoch"/> follows the
    /// epoch rules of real flight (a new one when the kind of motion changes), so a plain motion after a glide starts clean.
    /// </summary>
    internal void SetBob(Vector3 velocity, int epoch = 0) => SetFlight(new FlightMotion(velocity, 0, Vector3.Zero, 0, epoch));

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

    private (Vector3 Translation, Quaternion Rotation) lastOffset = (default, Quaternion.Identity);
    private bool haveLastOffset;

    /// <summary>How many reads of the driver's pose offset found no consistent copy (see <see cref="ReadOffset(out bool)"/>), and how many reads there were.</summary>
    public int OffsetReadFailures { get; private set; }
    public int OffsetReads { get; private set; }

    public (Vector3 Translation, Quaternion Rotation) ReadOffset() => ReadOffset(out _);

    /// <summary>
    /// The offset the driver applies (translation, rotation). A copy the driver is writing right now (odd sequence) or rewrote while it was read is read again;
    /// if no consistent copy turns up the last good one is returned and <paramref name="consistent"/> is false. Identity here would turn the world back to its
    /// start for that read, which 3D Flight's steering (it rotates the flight direction with this) shows as a snap.
    /// </summary>
    public (Vector3 Translation, Quaternion Rotation) ReadOffset(out bool consistent)
    {
        consistent = true;
        if (view is null) return (default, Quaternion.Identity);
        OffsetReads++;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int sequence = view.ReadInt32(60);
            if (sequence == 0) return (default, Quaternion.Identity);
            if ((sequence & 1) != 0) { Thread.SpinWait(100); continue; }
            Thread.MemoryBarrier();
            Vector3 translation = new(view.ReadSingle(64), view.ReadSingle(68), view.ReadSingle(72));
            Quaternion rotation = new(view.ReadSingle(76), view.ReadSingle(80), view.ReadSingle(84), view.ReadSingle(88));
            Thread.MemoryBarrier();
            if (sequence != view.ReadInt32(60)) continue;
            if (!float.IsFinite(rotation.LengthSquared()) || rotation.LengthSquared() <= .5f || !float.IsFinite(translation.LengthSquared())) break;
            lastOffset = (translation, rotation);
            haveLastOffset = true;
            return lastOffset;
        }
        consistent = false;
        OffsetReadFailures++;
        return haveLastOffset ? lastOffset : (default, Quaternion.Identity);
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

    /// <summary>
    /// Lets go: a glide with gravity, floor, bounce, ceiling and walls (or a cancel). Only while holding, unless <paramref name="force"/> is set: then it also starts the fall
    /// from rest after the offset was left standing (a stopped motion, the SteamVR dashboard).
    /// </summary>
    public void Finish(bool cancel, int resistance = 100, int spinResistance = 100, Matrix34? floor = null, float floorOffsetMeters = 0, int gravity = 0, bool bounce = false, float ceiling = 0, IReadOnlyList<DragWall>? walls = null, bool force = false)
    {
        if ((holding || force) && view is not null)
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

    /// <summary>Writes only the bounce floor (metres, the field <see cref="Finish"/> sets), so a glide or a held fall keeps an Auto floor current while the head moves.</summary>
    public void SetBounceFloor(float floorOffsetMeters) => view?.Write(52, floorOffsetMeters);

    /// <summary>
    /// The bounce floor that equals the driver's own no-bounce floor (dot(raw head, up) minus the floor plane's offset, Driver.cpp), so the bounce happens where the feet reach the floor.
    /// <paramref name="origin"/> is the calibration origin passed to <see cref="Finish"/>; <paramref name="rawHead"/> the head in tracking space.
    /// </summary>
    internal static float AutoBounceFloor(Matrix34 origin, System.Numerics.Vector3 rawHead)
    {
        var up = origin.Rotate(System.Numerics.Vector3.UnitY);
        return System.Numerics.Vector3.Dot(up, rawHead) - System.Numerics.Vector3.Dot(up, origin.Position);
    }

    private void SetBrake(int strength) => view?.Write(168, strength);

    public void Reset()
    {
        StopFlight();
        SetBrake(0);
        view?.Write(4, 0);
        holding = false;
    }

    /// <summary>The app is quitting: turns off flip, stick inversion, stick lock, flight and the command, which also clears the driver's offset.</summary>
    public void Dispose() => Close(reset: true);

    /// <summary>
    /// Lets go of the channel. Without <paramref name="reset"/> nothing is written: when the driver stopped answering it is not running frames, and if it comes back the offset in it
    /// must stay (the next open of the same driver instance keeps it). The driver itself resets when the app's heartbeat stops for 2 s.
    /// </summary>
    private void Close(bool reset)
    {
        if (view is not null) DebugLog.Write("Driver", "Channel closed");
        if (reset)
        {
            SetFlip(SpaceFlip.None);
            SetStickInvert(false);
            SetStickBlock(false);
            Reset();
        }
        holding = false;
        flightWritten = false;
        view?.Dispose();
        view = null;
        haveLastOffset = false;
        lastFlightOffset = default;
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
        if (!File.Exists(RegistryPath)) { Registered = RegisteredElsewhere = false; return; }
        try
        {
            using var registry = JsonDocument.Parse(File.ReadAllText(RegistryPath));
            ApplyRegistration(RegisteredFolders(registry.RootElement));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            InstallMessage = $"Could not read SteamVR driver registrations. {ex.Message}";
        }
    }

    /// <summary>Registered = this app's own folder is listed; a listed driver from any other folder is only RegisteredElsewhere (it is the old copy that loads).</summary>
    internal void ApplyRegistration(string[] folders)
    {
        Registered = folders.Any(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).Equals(Folder, StringComparison.OrdinalIgnoreCase));
        RegisteredElsewhere = folders.Length > 0 && !Registered;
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
            if (!File.Exists(RegistryPath)) throw new IOException("Start SteamVR once, then press Repair driver.");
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
