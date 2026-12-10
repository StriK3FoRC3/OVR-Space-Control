// Program: self-test checks for the pattern animation savings: one-pass RGBA to BGRA (same bytes as the old double swap, source untouched, odd sizes and tails), the colour space sent once per overlay handle, pooled pattern drawing (same pixels over several steps and sizes), the dashboard state read once per tick, the shared texture upload from a longer buffer. (The lit redraw rules, the partial desktop invalidation and the info bar picture reuse are checked in PatternAnimation and WristInfoBar.)
using System.Drawing.Drawing2D;

internal static partial class Program
{
    private static void TestAnimationSavings()
    {
        try
        {
            RgbaToBgraChecks();
            ColorSpaceOnceChecks();
            PooledPatternChecks();
            DashboardReadChecks();
        }
        finally { LitPattern.Time = 0; }
    }

    /// <summary>The one-pass conversion gives what the old swap in place gave, for every size around the vector widths (16 / 32 bytes) and with a tail under a pixel; the source stays as it was and nothing past it is written.</summary>
    private static void RgbaToBgraChecks()
    {
        var random = new Random(4);
        bool same = true, sourceKept = true, beyondKept = true;
        int[] lengths = [0, 4, 8, 12, 16, 20, 28, 32, 36, 44, 60, 64, 68, 124, 128, 132, 4 * 723, 4 * 441 + 4, 4 * 4099];
        foreach (int length in lengths)
        {
            var source = new byte[length];
            random.NextBytes(source);
            var keep = (byte[])source.Clone();
            var expected = (byte[])source.Clone();
            DashboardPanel.SwapRedBlue(expected);
            var target = new byte[length + 7];
            Array.Fill(target, (byte)0xAA);
            DashboardPanel.RgbaToBgra(source, target);
            same &= target.AsSpan(0, length).SequenceEqual(expected);
            sourceKept &= source.AsSpan().SequenceEqual(keep);
            beyondKept &= target.AsSpan(length).ToArray().All(b => b == 0xAA);
        }
        Check(same, "RGBA to BGRA in one pass gives the same bytes as the old two-pass swap for odd sizes and tails");
        Check(sourceKept && beyondKept, "RGBA to BGRA leaves the source buffer as it was and writes nothing past the pixels");
        // A reused, longer buffer holds the right image in its first bytes (the upload takes the length).
        var longer = new byte[64 * 4 + 40];
        random.NextBytes(longer);
        var image = longer.AsSpan(0, 64 * 4).ToArray();
        var reused = new byte[longer.Length];
        DashboardPanel.RgbaToBgra(image, reused);
        var swapped = (byte[])image.Clone();
        DashboardPanel.SwapRedBlue(swapped);
        Check(reused.AsSpan(0, image.Length).SequenceEqual(swapped), "A reusable buffer longer than the picture holds the converted picture in its first bytes");
        using var texture = DashboardTexture.TryCreate(-1, 8, 8);
        if (texture is null) return;
        bool rejects = false;
        try { texture.Upload(new byte[8 * 8 * 4 + 16], 8 * 8 * 4 + 16, 8, 8); } catch (ArgumentException) { rejects = true; }
        Check(rejects, "A texture upload refuses a length that does not fill the texture");
    }

    private static void ColorSpaceOnceChecks()
    {
        var once = new OverlayColorSpaces();
        bool first = once.NeedsSend(10), again = once.NeedsSend(10), other = once.NeedsSend(11);
        Check(first && !again && other && !once.NeedsSend(10) && !once.NeedsSend(11), "The colour space is sent once per overlay handle");
        once.Forget(10);
        Check(once.NeedsSend(10) && !once.NeedsSend(11), "A forgotten (destroyed) overlay handle gets the colour space again, the others do not");
    }

    /// <summary>Tone maps, scratch arrays and coloured bitmaps are reused: the same time of the same pattern gives the same pixels after other times, other sizes and other colours; a small tile equals the uncached full-size render; Fill into a canvas equals Render.</summary>
    private static void PooledPatternChecks()
    {
        var start = Rgb(0x6E00FF);
        var end = Rgb(0xFF3AA0);
        (int Width, int Height)[] sizes = [(40, 12), (13, 200), (120, 60), (300, 50), (47, 31), (300, 50), (120, 60)];
        long[] times = [0, 1000, 2000, 33_000, 1000, 0, 66_000, 2000];
        bool repeatable = true, equalsFull = true, fillEquals = true;
        var firstSeen = new Dictionary<(int, int, long), byte[]>();
        foreach (var (width, height) in sizes)
        {
            int seed = LitPattern.Seed("pool " + width + "x" + height);
            using var canvas = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(canvas);
            using var shape = new GraphicsPath();
            var area = new RectangleF(0, 0, width, height);
            shape.AddRectangle(area);
            foreach (long time in times)
            {
                using var rendered = LitPattern.Render(seed, width, height, start, end, time);
                var bytes = FrameBytes(rendered);
                if (firstSeen.TryGetValue((seed, width * 10000 + height, time), out var before)) repeatable &= before.AsSpan().SequenceEqual(bytes);
                else firstSeen[(seed, width * 10000 + height, time)] = bytes;
                if (Math.Min(width, height) < LitPattern.MinReducedSide)
                {
                    using var full = LitPattern.RenderFull(seed, width, height, start, end, time);
                    equalsFull &= FrameBytes(full).AsSpan().SequenceEqual(bytes);
                }
                LitPattern.Fill(g, shape, area, seed, start, end, time);
                fillEquals &= FrameBytes(canvas).AsSpan().SequenceEqual(bytes);
            }
            // New colours at an old time, then back: the rewritten bitmap holds exactly the colours asked for.
            LitPattern.Fill(g, shape, area, seed, Rgb(0x10A040), Rgb(0xF0F020), 1000);
            using var recoloured = LitPattern.Render(seed, width, height, Rgb(0x10A040), Rgb(0xF0F020), 1000);
            fillEquals &= FrameBytes(canvas).AsSpan().SequenceEqual(FrameBytes(recoloured));
            LitPattern.Fill(g, shape, area, seed, start, end, 1000);
            fillEquals &= FrameBytes(canvas).AsSpan().SequenceEqual(firstSeen[(seed, width * 10000 + height, 1000)]);
        }
        Check(repeatable, "A pooled pattern gives the same pixels at the same time after other times and sizes (tone maps and scratch arrays reused)");
        Check(equalsFull, "A small tile (full size, no reduction) equals the uncached full-size render at every time");
        Check(fillEquals, "Fill into a canvas (cached bitmap rewritten in place) equals Render, also after a colour change and back");
    }

    /// <summary>The dashboard's visible state is read from SteamVR once in a tick, however often it is asked; outside a tick every ask reads.</summary>
    private static void DashboardReadChecks()
    {
        using var ui = new MainWindow(connectOnShow: false);
        bool visible = true;
        ui.SetDashboardVisibleSourceForTest(() => visible);
        int reads = ui.DashboardVisibleReadsNow;
        ui.ReadDashboardVisibleForTest(6);
        Check(ui.DashboardVisibleReadsNow == reads + 1, $"Six asks inside one tick read the dashboard state once ({ui.DashboardVisibleReadsNow - reads})");
        visible = false;
        ui.ReadDashboardVisibleForTest(3);
        Check(ui.DashboardVisibleReadsNow == reads + 2, "The next tick reads again");
        reads = ui.DashboardVisibleReadsNow;
        bool a = ui.DashboardVisibleOutsideTickForTest();
        visible = true;
        bool b = ui.DashboardVisibleOutsideTickForTest();
        Check(!a && b && ui.DashboardVisibleReadsNow == reads + 2, "Outside a tick every ask reads a fresh value");
        ui.SetDashboardVisibleSourceForTest(null);
    }
}
