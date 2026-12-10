// LitPattern: the fill of a lit tile or wrist button, round liquid drops (metaballs) of Color 2 on Color 1, a different one for each option (seed = hash of the option text mixed with a per-run salt: new patterns after each app start) and a new one each time a button is activated (variant counter per scope and key: Variant, Seed(scope, key), Reroll); shared by the dashboard and the wrist menu. The shape (tone map) is cached without colours, so a colour change only re-colours it. Time moves the drops slowly like a lava lamp (time 0 = the static pattern); moving drops are computed at a quarter of the size and scaled up smoothly.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static unsafe class LitPattern
{
    /// <summary>Drops per pattern: about one per short side of length along the long side (times <see cref="DropsPerAspect"/>), at least <see cref="MinDrops"/>, plus 0 or 1 by seed.</summary>
    internal const int MinDrops = 1, MaxDrops = 3;
    internal const float DropsPerAspect = .2f;
    /// <summary>Radius of a drop in pixels as a share of the tile's size (<see cref="SizeOf"/>; the same in x and y: a circle). A drop is far bigger than a flat tile is high, so the tile cuts it off at the top and bottom.</summary>
    internal const float MinRadius = .55f, MaxRadius = .85f;
    /// <summary>Share of the area in the drop colour (chosen per seed inside this range; the threshold follows it). One or two drops with this share = huge drops.</summary>
    internal const float MinCover = .42f, MaxCover = .55f;
    /// <summary>Half width of the soft edge in pixels as a share of the tile's size (the same blur on every drop), and the least edge width in field units as a share of the threshold (keeps melting necks soft). Big values: the drops are colour clouds without a rim.</summary>
    internal const float EdgeShare = .30f, EdgeFloor = .5f;
    /// <summary>The size drops and blur are measured in: the side of the square with the tile's area, so a flat row and a wrist button of the same area get drops of the same size.</summary>
    private static float SizeOf(int width, int height) => MathF.Sqrt((float)width * height);

    /// <summary>The pattern time in milliseconds that <see cref="Fill"/> and <see cref="Render"/> use when none is given (the app's one pattern clock sets it; 0 = the static pattern).</summary>
    internal static long Time;
    /// <summary>A moving pattern is computed at 1/Reduction of the size per axis (the drops are huge and blurry) and scaled up with bilinear filtering; time 0 is always full size. Tiles under <see cref="MinReducedSide"/> pixels on a side stay full size.</summary>
    internal const int Reduction = 4, MinReducedSide = 16;
    /// <summary>Wander of a drop around its home place, as a share of the tile's size: two sine waves per axis (long period in seconds), so one wander takes 20 to 40 s and the drop travels about 15 to 30 % of the size each way. The radius breathes by about +-10 %.</summary>
    internal const float WanderBig = .14f, WanderBigRange = .05f, WanderSmall = .05f, WanderSmallRange = .03f, BreatheShare = .05f;
    internal const float PeriodBig = 20, PeriodBigRange = 12, PeriodSmall = 12, PeriodSmallRange = 8, PeriodBreathe = 28, PeriodBreatheRange = 16;
    /// <summary>The kernel reaches this much further than the drop's visible radius.</summary>
    private const float Reach = 1.9f;
    private const int CacheLimit = 300;

    private sealed class Entry
    {
        /// <summary>The tone map: full size when <see cref="Factor"/> is 1, else 1/Factor of the size per axis.</summary>
        public byte[] Tones = [];
        public int Factor;
        public long Time;
        /// <summary>The coloured bitmap; after a new tone map it is stale (not counted, not drawn) and is rewritten in place on the next use.</summary>
        public Bitmap? Image;
        public bool Stale;
        public int Start, End;

        public void Set(byte[] tones, int factor, long time)
        {
            (Tones, Factor, Time) = (tones, factor, time);
            Stale = true;
        }
    }

    private static readonly Dictionary<(int Seed, int Width, int Height), Entry> cache = [];
    private static int toneRenders;

    /// <summary>How many tone maps were computed so far (a colour change must not raise it).</summary>
    internal static int ToneRenders => Volatile.Read(ref toneRenders);
    /// <summary>Tone maps currently cached.</summary>
    internal static int CachedTones { get { lock (cache) return cache.Count; } }
    /// <summary>Coloured bitmaps currently cached (at most one per tone map).</summary>
    internal static int CachedImages { get { lock (cache) return cache.Values.Count(e => e.Image is not null && !e.Stale); } }

    /// <summary>Mixed into every seed: 0 = the fixed patterns (self-tests, previews); the app sets a random value once at start, so each run has other patterns but a key keeps its seed within the run.</summary>
    internal static int Salt;

    /// <summary>Sets <see cref="Salt"/> to a random non-zero value (normal app start only).</summary>
    internal static void Randomize() => Salt = Random.Shared.Next(1, int.MaxValue);

    /// <summary>A seed for an option (FNV-1a over the text, mixed with <see cref="Salt"/>); never <c>string.GetHashCode</c>, which changes on every app start.</summary>
    internal static int Seed(string key) => unchecked((int)KeyHash(key));

    private static uint KeyHash(string key)
    {
        uint hash = unchecked(2166136261 ^ (uint)Salt);
        foreach (char c in key)
        {
            hash = unchecked((hash ^ (uint)(c & 0xff)) * 16777619);
            hash = unchecked((hash ^ (uint)(c >> 8)) * 16777619);
        }
        return hash;
    }

    /// <summary>The two places a lit button can live; a dashboard label and a wrist entry key with the same text are kept apart.</summary>
    internal const string DashboardScope = "dashboard", WristScope = "wrist";
    private static readonly Dictionary<(string Scope, string Key), int> variants = [];

    /// <summary>How often the button was rerolled (0 = never: its first pattern).</summary>
    internal static int Variant(string scope, string key)
    {
        lock (cache) return variants.GetValueOrDefault((scope, key));
    }

    /// <summary>The seed of a button at its current variant. Variant 0 is exactly <see cref="Seed(string)"/>; variant n continues the same FNV-1a hash over the 4 bytes of n (the same number of rerolls gives the same pattern).</summary>
    internal static int Seed(string scope, string key)
    {
        lock (cache) return SeedAt(scope, key);
    }

    private static int SeedAt(string scope, string key)
    {
        int variant = variants.GetValueOrDefault((scope, key));
        if (variant == 0) return Seed(key);
        uint hash = KeyHash(key);
        for (int i = 0; i < 4; i++) hash = unchecked((hash ^ (uint)((variant >> 8 * i) & 0xff)) * 16777619);
        return unchecked((int)hash);
    }

    /// <summary>A button was activated: it gets its next pattern. The cache entries of the old pattern (every size) are dropped, so a button activated again and again never grows the cache.</summary>
    internal static void Reroll(string scope, string key)
    {
        lock (cache)
        {
            int oldSeed = SeedAt(scope, key);
            variants[(scope, key)] = variants.GetValueOrDefault((scope, key)) + 1;
            foreach (var old in cache.Where(pair => pair.Key.Seed == oldSeed).ToList())
            {
                old.Value.Image?.Dispose();
                cache.Remove(old.Key);
            }
        }
    }

    /// <summary>Self-test: every button back to its first pattern (the variants are static, so each test topic starts clean).</summary>
    internal static void ResetVariants()
    {
        lock (cache) variants.Clear();
    }

    /// <summary>Fills <paramref name="shape"/> with the pattern of <paramref name="seed"/> laid over <paramref name="bounds"/>. Every pixel is a mix of <paramref name="start"/> and <paramref name="end"/> only.</summary>
    internal static void Fill(Graphics g, GraphicsPath shape, RectangleF bounds, int seed, Color start, Color end, long? timeMs = null)
    {
        int width = Math.Max(1, (int)MathF.Ceiling(bounds.Width)), height = Math.Max(1, (int)MathF.Ceiling(bounds.Height));
        lock (cache)
        {
            var entry = EntryFor(seed, width, height, timeMs ?? Time);
            int startArgb = start.ToArgb(), endArgb = end.ToArgb();
            if (entry.Image is null || entry.Stale || entry.Start != startArgb || entry.End != endArgb)
            {
                // New colours or a new tone map: the one coloured bitmap of this shape is rewritten (in place when the size is the same; the brush below is not alive yet).
                entry.Image = Colorize(entry, width, height, start, end, entry.Image);
                (entry.Start, entry.End, entry.Stale) = (startArgb, endArgb, false);
            }
            using var brush = new TextureBrush(entry.Image, WrapMode.Clamp);
            brush.TranslateTransform(bounds.X, bounds.Y);
            g.FillPath(brush, shape);
        }
    }

    /// <summary>The pattern as an opaque bitmap (the caller disposes it). Same seed, size and colours always give the same pixels.</summary>
    internal static Bitmap Render(int seed, int width, int height, Color start, Color end, long? timeMs = null)
    {
        lock (cache) return Colorize(EntryFor(seed, width, height, timeMs ?? Time), width, height, start, end);
    }

    /// <summary>Self-test: the pattern at a time with no size reduction and no cache (to compare with the reduced one).</summary>
    internal static Bitmap RenderFull(int seed, int width, int height, Color start, Color end, long timeMs)
    {
        lock (cache)
        {
            var entry = new Entry();
            var (tones, factor) = Tones(seed, width, height, timeMs, full: true);
            entry.Set(tones, factor, timeMs);
            return Colorize(entry, width, height, start, end);
        }
    }

    /// <summary>The tone map of a seed and size at a time. One entry per seed and size: a new time replaces its tones (so a moving pattern never fills the cache).</summary>
    private static Entry EntryFor(int seed, int width, int height, long time)
    {
        var key = (seed, width, height);
        if (cache.TryGetValue(key, out var entry))
        {
            if (entry.Time != time || entry.Tones.Length == 0)
            {
                // The old tone array is rewritten when the map has the same size (a moving pattern keeps its size).
                var (tones, factor) = Tones(seed, width, height, time, reuse: entry.Tones);
                entry.Set(tones, factor, time);
            }
            return entry;
        }
        if (cache.Count >= CacheLimit)
        {
            foreach (var old in cache.Values) old.Image?.Dispose();
            cache.Clear();
        }
        var (map, mapFactor) = Tones(seed, width, height, time);
        entry = new Entry();
        entry.Set(map, mapFactor, time);
        return cache[key] = entry;
    }

    // Scratch arrays of the drawing, reused (every use is inside lock (cache)); a very big request is made fresh and not kept.
    private const int MaxScratch = 1 << 20;
    private static float[] fieldScratch = [], rawScratch = [];
    private static readonly int[] tableScratch = new int[256];
    private static int[] histogramScratch = [], x0Scratch = [], x1Scratch = [], fxScratch = [];

    private static T[] Scratch<T>(ref T[] buffer, int length)
    {
        if (length > MaxScratch) return new T[length];
        if (buffer.Length < length) buffer = new T[length];
        return buffer;
    }

    /// <summary>
    /// The tone map as an opaque bitmap: a 256 step table from the start to the end colour applied to the tones (a reduced map is scaled up with bilinear filtering on the way).
    /// <paramref name="reuse"/> (a bitmap of this size from before) is rewritten and returned; another size is disposed and a new bitmap made.
    /// </summary>
    private static Bitmap Colorize(Entry entry, int width, int height, Color start, Color end, Bitmap? reuse = null)
    {
        var table = tableScratch;
        for (int i = 0; i < 256; i++)
            table[i] = unchecked((int)0xff000000) | Lerp(start.R, end.R, i) << 16 | Lerp(start.G, end.G, i) << 8 | Lerp(start.B, end.B, i);
        var tones = entry.Tones;
        int factor = entry.Factor, smallWidth = factor == 1 ? width : (width + factor - 1) / factor, smallHeight = factor == 1 ? height : (height + factor - 1) / factor;
        int[]? x0 = null, x1 = null, fx = null;
        if (factor > 1)
        {
            (x0, x1, fx) = (Scratch(ref x0Scratch, width), Scratch(ref x1Scratch, width), Scratch(ref fxScratch, width));
            for (int x = 0; x < width; x++)
            {
                float source = (x + .5f) / factor - .5f;
                int index = (int)MathF.Floor(source);
                fx[x] = (int)((source - index) * 256);
                (x0[x], x1[x]) = (Math.Clamp(index, 0, smallWidth - 1), Math.Clamp(index + 1, 0, smallWidth - 1));
            }
        }
        Bitmap bitmap;
        if (reuse is not null && reuse.Width == width && reuse.Height == height) bitmap = reuse;
        else
        {
            reuse?.Dispose();
            bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        }
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                int* row = (int*)((byte*)data.Scan0 + (long)y * data.Stride);
                if (factor == 1)
                {
                    int offset = y * width;
                    for (int x = 0; x < width; x++) row[x] = table[tones[offset + x]];
                }
                else
                {
                    float source = (y + .5f) / factor - .5f;
                    int index = (int)MathF.Floor(source), fy = (int)((source - index) * 256);
                    int top = Math.Clamp(index, 0, smallHeight - 1) * smallWidth, bottom = Math.Clamp(index + 1, 0, smallHeight - 1) * smallWidth;
                    for (int x = 0; x < width; x++)
                    {
                        int a = x0![x], b = x1![x], f = fx![x];
                        int upper = tones[top + a] * (256 - f) + tones[top + b] * f, lower = tones[bottom + a] * (256 - f) + tones[bottom + b] * f;
                        row[x] = table[(upper * (256 - fy) + lower * fy + 32768) >> 16];
                    }
                }
            }
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    private static int Lerp(byte a, byte b, int step) => Math.Clamp((int)MathF.Round(a + (b - a) * (step / 255f)), Math.Min(a, b), Math.Max(a, b));

    private readonly record struct Drop(float X, float Y, float Radius);

    /// <summary>
    /// The shape: one byte per pixel (0 = start colour, 255 = end colour). Every drop adds a round fall-off (same radius in x and y), the sum goes through a soft threshold, so drops that touch melt together.
    /// The threshold is picked so the drops cover a share of the area between <see cref="MinCover"/> and <see cref="MaxCover"/>.
    /// </summary>
    private static (byte[] Tones, int Factor) Tones(int seed, int width, int height, long time, bool full = false, byte[]? reuse = null)
    {
        Interlocked.Increment(ref toneRenders);
        var drops = Drops(seed, width, height, out float cover);
        float size = SizeOf(width, height);
        if (time == 0) return (ToneMap(drops, cover, width, height, size, reuse), 1);
        // Moving: the drops wander, and the map is made at a smaller size (the drop coordinates, radii and blur all scale with it; the result is scaled up when it is coloured).
        drops = Wander(drops, seed, time, size);
        int factor = !full && Math.Min(width, height) >= MinReducedSide ? Reduction : 1;
        if (factor > 1)
            for (int i = 0; i < drops.Length; i++) drops[i] = new Drop(drops[i].X / factor, drops[i].Y / factor, drops[i].Radius / factor);
        return (ToneMap(drops, cover, (width + factor - 1) / factor, (height + factor - 1) / factor, size / factor, reuse), factor);
    }

    /// <summary>The drops at a time: each moves on its own smooth path (two sine waves per axis, its own periods and phases from the seed) and breathes a little. At time 0 nothing moves (every wave is taken relative to its start).</summary>
    private static Drop[] Wander(Drop[] drops, int seed, long timeMs, float size)
    {
        double t = timeMs / 1000.0;
        var moved = new Drop[drops.Length];
        for (int i = 0; i < drops.Length; i++)
        {
            // Own random numbers, so the home places of the static pattern never change.
            uint state = unchecked((uint)seed * 2246822519u + (uint)(i + 1) * 3266489917u + 0x27D4EB2Fu);
            double Next()
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                return (state & 0xffffff) / (double)0x1000000;
            }
            double Wave(double amplitude, double period)
            {
                double phase = 2 * Math.PI * Next();
                return amplitude * (Math.Sin(2 * Math.PI * t / period + phase) - Math.Sin(phase));
            }
            for (int k = 0; k < 4; k++) Next();
            double dx = Wave(size * (WanderBig + WanderBigRange * Next()), PeriodBig + PeriodBigRange * Next()) + Wave(size * (WanderSmall + WanderSmallRange * Next()), PeriodSmall + PeriodSmallRange * Next());
            double dy = Wave(size * (WanderBig + WanderBigRange * Next()), PeriodBig + PeriodBigRange * Next()) + Wave(size * (WanderSmall + WanderSmallRange * Next()), PeriodSmall + PeriodSmallRange * Next());
            double breathe = 1 + Wave(BreatheShare, PeriodBreathe + PeriodBreatheRange * Next());
            moved[i] = new Drop(drops[i].X + (float)dx, drops[i].Y + (float)dy, drops[i].Radius * (float)breathe);
        }
        return moved;
    }

    /// <summary>The tone map of drops on a map of this size; <paramref name="size"/> is the map's size measure (blur width follows it).</summary>
    private static byte[] ToneMap(Drop[] drops, float cover, int width, int height, float size, byte[]? reuse = null)
    {
        int count = width * height;
        var field = Scratch(ref fieldScratch, count);
        Array.Clear(field, 0, count);
        foreach (var drop in drops)
        {
            float reach = drop.Radius * Reach, reach2 = reach * reach;
            int x0 = Math.Max(0, (int)MathF.Floor(drop.X - reach)), x1 = Math.Min(width - 1, (int)MathF.Ceiling(drop.X + reach));
            int y0 = Math.Max(0, (int)MathF.Floor(drop.Y - reach)), y1 = Math.Min(height - 1, (int)MathF.Ceiling(drop.Y + reach));
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + .5f - drop.Y;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - drop.X;
                    float q = (dx * dx + dy * dy) / reach2;
                    if (q >= 1) continue;
                    float w = 1 - q;
                    field[y * width + x] += w * w * w;
                }
            }
        }
        float max = 0;
        for (int k = 0; k < count; k++) max = Math.Max(max, field[k]);
        max = Math.Max(max, .001f);
        // Threshold = the field value above which `cover` of the pixels lie (histogram of the field).
        const int bins = 1024;
        var histogram = Scratch(ref histogramScratch, bins + 1);
        Array.Clear(histogram, 0, bins + 1);
        for (int k = 0; k < count; k++) histogram[(int)(field[k] / max * bins)]++;
        int target = (int)(cover * count), above = 0, bin = bins;
        while (bin > 0 && above + histogram[bin] < target) above += histogram[bin--];
        float threshold = Math.Max(bin / (float)bins * max, .02f);
        float blur = EdgeShare * size, floor = threshold * EdgeFloor;
        var raw = Scratch(ref rawScratch, count);
        float low = 1, high = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float gx = (field[y * width + Math.Min(x + 1, width - 1)] - field[y * width + Math.Max(x - 1, 0)]) / 2;
                float gy = (field[Math.Min(y + 1, height - 1) * width + x] - field[Math.Max(y - 1, 0) * width + x]) / 2;
                // Distance to the edge in pixels is about (field - threshold) / gradient: the edge is blurred over the same number of pixels on every drop.
                float half = Math.Max(MathF.Sqrt(gx * gx + gy * gy) * blur, floor);
                float t = Math.Clamp((field[i] - (threshold - half)) / (2 * half), 0f, 1f);
                raw[i] = t;
                low = Math.Min(low, t);
                high = Math.Max(high, t);
            }
        // A very wide blur can leave a pattern short of one colour: the tones are spread about the middle (the drop's rim stays where it is, so the area share holds) until both colours show in full.
        float margin = Math.Min(.5f - low, high - .5f);
        float spread = margin >= .5f ? 1 : .5f / Math.Max(margin, .05f);
        var tones = reuse is not null && reuse.Length == count ? reuse : new byte[count];
        for (int i = 0; i < count; i++)
        {
            float t = Math.Clamp(.5f + (raw[i] - .5f) * spread, 0f, 1f);
            tones[i] = (byte)MathF.Round(t * t * (3 - 2 * t) * 255);
        }
        return tones;
    }

    /// <summary>The drops of a seed in pixels. They are spread in strips along the long side so a wide tile gets drops along its whole length; sizes come from the shorter side.</summary>
    private static Drop[] Drops(int seed, int width, int height, out float cover)
    {
        uint state = unchecked((uint)seed) * 2654435761u + 0x9E3779B9u;
        float Next()
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            return (state & 0xffffff) / (float)0x1000000;
        }
        for (int i = 0; i < 4; i++) Next();
        bool wide = width >= height;
        float along = wide ? width : height, across = wide ? height : width;
        int count = Math.Clamp((int)MathF.Round(along / across * DropsPerAspect), MinDrops, MaxDrops) + (Next() < .5f ? 0 : 1);
        cover = MinCover + (MaxCover - MinCover) * Next();
        // A wide tile gets one row of drops (up and down in turn); a button or card gets a jittered grid, so the drops do not line up into a band.
        // Never more columns than drops: the drops must reach the far end of a wide tile.
        int columns = Math.Clamp((int)MathF.Round(MathF.Sqrt(count * along / across)), 1, count), rows = (count + columns - 1) / columns;
        float size = SizeOf(width, height);
        var drops = new Drop[count];
        for (int i = 0; i < count; i++)
        {
            int column = i % columns, row = i / columns;
            float a = (column + (row & 1) * .5f + .2f + .6f * Next()) / (columns + (rows > 1 ? .5f : 0)) * along;
            float c = rows == 1 ? across * ((i & 1) == 0 ? .12f + .3f * Next() : .58f + .3f * Next()) : (row + .2f + .6f * Next()) / rows * across;
            drops[i] = new Drop(wide ? a : c, wide ? c : a, size * (MinRadius + (MaxRadius - MinRadius) * Next()));
        }
        return drops;
    }
}
