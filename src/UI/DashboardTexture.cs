// DashboardTexture: shared D3D11 textures for overlays.
using System.Runtime.InteropServices;

internal sealed unsafe class DashboardTexture : IDisposable
{
    private const uint BgraSupport = 0x20, Bgra8Unorm = 87, ShaderResourceAndRenderTarget = 0x28, Shared = 0x2;
    private const uint D3d11SdkVersion = 7;
    private const int HardwareDriver = 1, AdapterDriver = 0;
    private const int EnumAdapters1 = 12, CreateTexture2D = 5, CreateQuery = 24;
    private const int End = 28, GetData = 29, UpdateSubresource = 48, Flush = 111;
    private static readonly Guid FactoryId = new("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1

    private nint device, context, uploadComplete;
    private const int MaxSlowUploads = 5, MaxSizes = 4;
    private readonly List<SizedPair> pairs = new();
    private SizedPair? first, lastHandedOut;
    private long useCounter;

    /// <summary>Two alternating shared textures of one size, with their own upload state.</summary>
    private sealed class SizedPair
    {
        public uint Width, Height;
        public readonly nint[] Textures = new nint[2];
        public int Next, SlowUploads;
        public bool HasShown;
        public long LastUsed;
    }

    public static DashboardTexture? TryCreate(int adapterIndex) => TryCreate(adapterIndex, DashboardPanel.Width, DashboardPanel.Height);

    /// <summary>Two shared textures used alternately, so SteamVR never samples one while it is being written.</summary>
    public static DashboardTexture? TryCreate(int adapterIndex, int width, int height)
    {
        nint factory = 0, adapter = 0;
        var target = new DashboardTexture();
        bool created = false;
        try
        {
            if (adapterIndex >= 0 &&
                (CreateDXGIFactory1(in FactoryId, out factory) < 0 ||
                ((delegate* unmanaged<nint, uint, nint*, int>)Slot(factory, EnumAdapters1))
                    (factory, (uint)adapterIndex, &adapter) < 0))
                return null;

            if (D3D11CreateDevice(adapter, adapter == 0 ? HardwareDriver : AdapterDriver, 0, BgraSupport,
                0, 0, D3d11SdkVersion, out target.device, 0, out target.context) < 0)
                return null;

            if ((target.first = target.CreatePair((uint)width, (uint)height)) is null)
                return null;
            target.pairs.Add(target.first);

            var query = new QueryDescription(); // D3D11_QUERY_EVENT
            nint completion = 0;
            if (((delegate* unmanaged<nint, QueryDescription*, nint*, int>)Slot(target.device, CreateQuery))
                (target.device, &query, &completion) < 0)
                return null;
            target.uploadComplete = completion;
            created = true;
            return target;
        }
        finally
        {
            if (!created) target.Dispose();
            Release(ref adapter);
            Release(ref factory);
        }
    }

    private SizedPair? CreatePair(uint width, uint height)
    {
        var description = new TextureDescription
        {
            Width = width, Height = height,
            MipLevels = 1, ArraySize = 1, Format = Bgra8Unorm, SampleCount = 1,
            BindFlags = ShaderResourceAndRenderTarget, MiscFlags = Shared
        };
        var pair = new SizedPair { Width = width, Height = height };
        for (int i = 0; i < pair.Textures.Length; i++)
        {
            nint texture = 0;
            if (((delegate* unmanaged<nint, TextureDescription*, nint, nint*, int>)Slot(device, CreateTexture2D))
                (device, &description, 0, &texture) < 0)
            {
                Release(pair);
                return null;
            }
            pair.Textures[i] = texture;
        }
        return pair;
    }

    /// <summary>Upload at the size this instance was created with (the dashboard).</summary>
    public nint Upload(byte[] bgra) => Upload(first ?? throw new InvalidOperationException("No default texture size."), bgra);

    /// <summary>
    /// Upload an image of any size: each size keeps its own alternating pair, created on demand. At most four sizes are kept;
    /// the least recently used pair is released (never the one handed out last, never the dashboard pair). Returns 0 when the pair cannot be created.
    /// </summary>
    public nint Upload(byte[] bgra, int width, int height) => Upload(bgra, bgra.Length, width, height);

    /// <summary>The same with a reusable buffer: the first <paramref name="length"/> bytes of <paramref name="bgra"/> are the image (they must fill the texture).</summary>
    public nint Upload(byte[] bgra, int length, int width, int height)
    {
        if (length != (long)width * height * 4 || length > bgra.Length)
            throw new ArgumentException("Pixels must fill the texture.", nameof(bgra));
        SizedPair? pair = null;
        foreach (var p in pairs)
            if (p.Width == width && p.Height == height) { pair = p; break; }
        if (pair is null)
        {
            if (pairs.Count >= MaxSizes)
            {
                SizedPair? oldest = null;
                foreach (var p in pairs)
                    if (p != lastHandedOut && p != first && (oldest is null || p.LastUsed < oldest.LastUsed)) oldest = p;
                // Four pairs, two excluded at most: one always remains.
                if (oldest is not null)
                {
                    pairs.Remove(oldest);
                    Release(oldest);
                }
            }
            pair = CreatePair((uint)width, (uint)height);
            if (pair is null) return 0;
            pairs.Add(pair);
        }
        return Upload(pair, bgra, length);
    }

    private nint Upload(SizedPair pair, byte[] bgra) => Upload(pair, bgra, bgra.Length);

    private nint Upload(SizedPair pair, byte[] bgra, int length)
    {
        uint rowPitch = pair.Width * 4;
        if (length != rowPitch * pair.Height)
            throw new ArgumentException("Dashboard pixels must fill the texture.", nameof(bgra));
        pair.LastUsed = ++useCounter;

        // Follow Tracker Smoothing: write the back texture and wait before handing it to SteamVR.
        nint texture = pair.Textures[pair.Next];
        fixed (byte* pixels = bgra)
            ((delegate* unmanaged<nint, nint, uint, nint, byte*, uint, uint, void>)Slot(context, UpdateSubresource))
                (context, texture, 0, 0, pixels, rowPitch, 0);
        ((delegate* unmanaged<nint, nint, void>)Slot(context, End))(context, uploadComplete);
        ((delegate* unmanaged<nint, void>)Slot(context, Flush))(context);

        long deadline = AppClock.Ms + 200;
        int result;
        var spin = new SpinWait();
        while ((result = ((delegate* unmanaged<nint, nint, nint, uint, uint, int>)Slot(context, GetData))
            (context, uploadComplete, 0, 0, 0)) == 1)
        {
            if (AppClock.Ms >= deadline) return Stalled(pair);
            // Spin first (a finished GPU copy is usually done within a millisecond); Sleep(1) can cost a whole timer quantum.
            if (spin.Count < 20) spin.SpinOnce(sleep1Threshold: -1); else Thread.Sleep(1);
        }
        if (result != 0) return Stalled(pair);

        pair.SlowUploads = 0;
        pair.HasShown = true;
        pair.Next ^= 1;
        lastHandedOut = pair;
        return texture;
    }

    /// <summary>
    /// A slow or failed upload: show the last finished texture again (one stale frame) and only report failure (0) after
    /// several in a row, or when nothing was shown yet. The caller drops the texture on 0.
    /// </summary>
    private nint Stalled(SizedPair pair)
    {
        if (!pair.HasShown || ++pair.SlowUploads >= MaxSlowUploads) return 0;
        lastHandedOut = pair;
        return pair.Textures[pair.Next ^ 1];
    }

    private static void Release(SizedPair pair)
    {
        for (int i = 0; i < pair.Textures.Length; i++) Release(ref pair.Textures[i]);
    }

    public void Dispose()
    {
        Release(ref uploadComplete);
        foreach (var pair in pairs) Release(pair);
        pairs.Clear();
        first = lastHandedOut = null;
        Release(ref context);
        Release(ref device);
    }

    private static nint Slot(nint instance, int index) => (*(nint**)instance)[index];

    private static void Release(ref nint instance)
    {
        if (instance == 0) return;
        Marshal.Release(instance);
        instance = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality;
        public uint Usage, BindFlags, CpuAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryDescription
    {
        public uint Query, MiscFlags;
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(in Guid interfaceId, out nint factory);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags,
        nint featureLevels, uint featureLevelCount, uint sdkVersion, out nint device, nint featureLevel, out nint context);
}
