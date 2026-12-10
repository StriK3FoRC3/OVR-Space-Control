// Program: self-test checks for the wrist menu press bob (spring, pressed button move, button sprite and panel without it, click wiring).
using System.Numerics;

internal static partial class Program
{
    private static void TestWristPressBob()
    {
        var rest = new WristPressBob();
        var identity = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
        var left = WristMenu.DefaultPose(WristMenuHand.Left);
        Check(!rest.Active && rest.Button(.16f) == WristButtonBob.None, "A wrist press bob at rest is not active and moves no button");
        bool noneKeeps = true;
        foreach (int s in new[] { -1, 0, 3 })
            noneKeeps &= WristButtonBob.None.Pose(s, left) == left && WristButtonBob.None.Pose(s, identity) == identity && WristButtonBob.None.Width(s, .16f) == .16f;
        Check(noneKeeps, "WristButtonBob.None leaves every slot's pose and width unchanged");

        // One press from rest, 1 ms steps.
        var bob = new WristPressBob();
        bob.Press(2);
        float max = 0, min = 0, maxAt = 0, restAt = -1;
        for (int i = 1; i <= 1500; i++)
        {
            bob.Step(.001f);
            if (bob.Position > max) (max, maxAt) = (bob.Position, i);
            min = Math.Min(min, bob.Position);
            if (restAt < 0 && !bob.Active) restAt = i;
        }
        string numbers = $"max {max:F3} at {maxAt} ms, min {min:F3}, rest at {restAt} ms";
        Check(max is > .97f and < 1.03f && maxAt is >= 20 and <= 80, "The wrist press bob peaks at about 1 between 20 and 80 ms (" + numbers + ")");
        Check(min < -.15f && min > -.45f, "The wrist press bob pops forward by more than 0.15 and less than 0.45 (" + numbers + ")");
        Check(restAt > 0 && restAt < 1000, "The wrist press bob comes to rest before one second (" + numbers + ")");
        Check(bob.Position == 0 && bob.Velocity == 0 && bob.Slot == -1 && !bob.Active, "The wrist press bob ends exactly at rest with no slot");

        // Frame-rate independence.
        var a = new WristPressBob(); var b = new WristPressBob(); var c = new WristPressBob();
        a.Press(0); b.Press(0); c.Press(0);
        for (int i = 0; i < 100; i++) a.Step(.001f);
        for (int i = 0; i < 10; i++) b.Step(.01f);
        c.Step(.1f);
        Check(MathF.Abs(a.Position - b.Position) < 1e-3f && MathF.Abs(a.Position - c.Position) < 1e-3f
            && MathF.Abs(a.Velocity - b.Velocity) < 1e-3f && MathF.Abs(a.Velocity - c.Velocity) < 1e-3f,
            $"The wrist press bob gives the same result at 1, 10 and 100 ms steps ({a.Position:F4}, {b.Position:F4}, {c.Position:F4})");

        // Fast clicks.
        var fast = new WristPressBob();
        float fastMax = 0, fastMin = 0;
        for (int ms = 0; ms < 2000; ms++)
        {
            if (ms % 30 == 0) fast.Press(1);
            fast.Step(.001f);
            fastMax = Math.Max(fastMax, fast.Position);
            fastMin = Math.Min(fastMin, fast.Position);
        }
        Check(fastMax <= 1.15f && fastMin >= -.45f, $"Fast repeated wrist clicks keep the bob between -0.45 and 1.15 (max {fastMax:F3}, min {fastMin:F3})");
        for (int ms = 0; ms < 1000; ms++) fast.Step(.001f);
        Check(!fast.Active, "The wrist press bob rests within a second after the last fast click");

        // Bad steps and reset.
        var odd = new WristPressBob();
        odd.Press(3);
        odd.Step(.02f);
        var (px, pv) = (odd.Position, odd.Velocity);
        odd.Step(0); odd.Step(-1); odd.Step(float.NaN);
        Check(odd.Position == px && odd.Velocity == pv, "Zero, negative and NaN steps do not change the wrist press bob");
        odd.Reset();
        Check(!odd.Active && odd.Position == 0 && odd.Velocity == 0 && odd.Slot == -1, "Reset puts a moving wrist press bob back to rest");

        // Button move while pressed in.
        var moving = new WristPressBob();
        moving.Press(4);
        moving.Step(.04f);
        Check(moving.Position > 0, "The wrist press bob is pressed in 40 ms after a click");
        var button = moving.Button(.16f);
        Check(button.Slot == 4 && MathF.Abs(button.Depth - WristPressBob.DipFor(.16f) * moving.Position) < 1e-7f
            && MathF.Abs(button.Squeeze - WristPressBob.ButtonSqueeze * moving.Position) < 1e-7f,
            "The pressed wrist button's move has its slot, the dip times Position and the squeeze times Position");
        foreach (var panel in new[] { identity, left })
        {
            var shown = button.Pose(4, panel);
            var expected = panel.Position + panel.Rotate(Vector3.UnitZ) * -button.Depth;
            Check(Vector3.Distance(shown.Position, expected) < 1e-6f
                && MathF.Abs(shown.XX - panel.XX) < 1e-6f && MathF.Abs(shown.XY - panel.XY) < 1e-6f && MathF.Abs(shown.XZ - panel.XZ) < 1e-6f
                && MathF.Abs(shown.YX - panel.YX) < 1e-6f && MathF.Abs(shown.YY - panel.YY) < 1e-6f && MathF.Abs(shown.YZ - panel.YZ) < 1e-6f
                && MathF.Abs(shown.ZX - panel.ZX) < 1e-6f && MathF.Abs(shown.ZY - panel.ZY) < 1e-6f && MathF.Abs(shown.ZZ - panel.ZZ) < 1e-6f,
                "A pressed wrist button dips back along the panel's own Z axis and keeps its rotation");
            Check(button.Pose(3, panel) == panel && button.Pose(-1, panel) == panel, "Another wrist button's pose does not move while one is pressed");
        }
        Check(MathF.Abs(WristPressBob.DipFor(.016f) - WristPressBob.MinDip) < 1e-9f && MathF.Abs(WristPressBob.DipFor(.4f) - WristPressBob.MaxDip) < 1e-9f
            && MathF.Abs(WristPressBob.DipFor(.16f) - .0048f) < 1e-6f, "The wrist press dip is clamped between 1.5 and 9 mm and 4.8 mm at the default width");
        Check(button.Width(4, .16f) < .16f && button.Width(3, .16f) == .16f && button.Width(-1, .16f) == .16f,
            "Only the pressed wrist button is narrower while pressed in");
        var popped = new WristPressBob();
        popped.Press(0);
        for (int i = 0; i < 1000 && popped.Position >= -.1f; i++) popped.Step(.001f);
        var poppedButton = popped.Button(.16f);
        Check(popped.Position < 0 && poppedButton.Depth < 0 && poppedButton.Width(0, .16f) > .16f, "The wrist button is wider and pushed forward while it pops");

        // A different slot starts clean; the same slot keeps the spring.
        var other = new WristPressBob();
        other.Press(1);
        other.Step(.03f);
        float keptPosition = other.Position;
        other.Press(1);
        Check(other.Slot == 1 && other.Position == keptPosition, "A second click on the same wrist button keeps its position");
        other.Press(2);
        Check(other.Slot == 2 && other.Position == 0 && other.Velocity == WristPressBob.Kick, "A click on another wrist button starts that button from rest");

        TestWristButtonImages();
        TestWristSharedTextures();

        // Wiring: a click starts the bob and still runs the entry.
        using var window = new MainWindow(connectOnShow: false);
        var entries = window.WristLayoutNow.Entries;
        int slot = -1;
        for (int i = 0; i < entries.Count && slot < 0; i++)
            if (entries[i].Toggle is null && entries[i].Mode != window.WristShownMode) slot = i;
        Check(slot >= 0, "The default wrist menu has a mode button other than the selected mode");
        var wasShown = window.WristShownMode;
        window.ClickWristSlotForTest(slot);
        Check(window.WristBobNow.Active && window.WristBobNow.Slot == slot && window.WristShownMode == entries[slot].Mode && window.WristShownMode != wasShown,
            "Clicking a wrist menu slot starts the press bob on that slot and still selects its mode");
    }

    /// <summary>Panel without the bobbing button, the button sprite and its pose.</summary>
    private static void TestWristButtonImages()
    {
        var layout = WristLayout.All;
        int pw = layout.UploadSize.Width;
        Check(layout.UploadSize == layout.TextureSize, "The default wrist layout uploads at texture size (the image checks need that)");
        var active = TeleportMode.SpaceDrag;
        int selected = WristMenu.SelectedSlot(active, layout);
        int plain = layout.Items.First(i => i != selected && layout.Entries[i].Toggle is null);
        Check(selected >= 0, "The default wrist layout outlines the active mode");

        var full = WristMenu.Render(active, layout);
        Check(full.AsSpan().SequenceEqual(WristMenu.Render(active, layout, omitSlot: -1)), "Render with omitSlot -1 is byte-identical to the plain render");

        foreach (int slot in new[] { plain, selected })
        {
            var b = layout.Bounds(slot);
            var padded = Rectangle.Inflate(b, WristMenu.OutlinePad, WristMenu.OutlinePad);
            var omitted = WristMenu.Render(active, layout, omitSlot: slot);
            int outsideDiff = 0, insideDiff = 0;
            for (int y = 0; y < layout.TextureHeight; y++)
                for (int x = 0; x < layout.TextureWidth; x++)
                {
                    int o = (y * pw + x) * 4;
                    bool same = full[o] == omitted[o] && full[o + 1] == omitted[o + 1] && full[o + 2] == omitted[o + 2] && full[o + 3] == omitted[o + 3];
                    if (!padded.Contains(x, y)) { if (!same) outsideDiff++; }
                    else if (b.Contains(x, y) && !same) insideDiff++;
                }
            Check(outsideDiff == 0, $"Omitting wrist button {slot} leaves every pixel outside it unchanged ({outsideDiff} differ)");
            Check(insideDiff > 0, $"Omitting wrist button {slot} removes its paint from the panel");

            var clear = WristMenu.Render(active, layout, drawBackground: false, omitSlot: slot);
            bool allClear = true;
            for (int y = b.Top; y < b.Bottom && allClear; y++)
                for (int x = b.Left; x < b.Right; x++)
                    if (clear[(y * pw + x) * 4 + 3] != 0) { allClear = false; break; }
            Check(allClear, $"Without the panel background the omitted wrist button {slot} leaves a fully transparent hole");

            // A point inside the button equals the panel background taken from the gap next to it.
            var withBackground = WristMenu.Render(active, layout, omitSlot: slot);
            int inside = ((b.Y + b.Height / 2) * pw + b.X + b.Width / 2) * 4, gap = ((b.Y + b.Height / 2) * pw + b.X - WristMenu.Gap / 2) * 4;
            Check(withBackground.AsSpan(inside, 4).SequenceEqual(withBackground.AsSpan(gap, 4)), $"With the panel background the omitted wrist button {slot} shows the background");

            // The sprite equals the transparent-panel render, pixel for pixel; the lit face's diagonal gradient is rounded per position, so a few pixels may be one level off in one channel.
            var transparent = WristMenu.Render(active, layout, drawBackground: false);
            var sprite = WristMenu.RenderButton(active, layout, slot, null, true, default);
            var size = WristMenu.ButtonTextureSize(layout, slot);
            Check(size == new Size(b.Width + 2 * WristMenu.OutlinePad, b.Height + 2 * WristMenu.OutlinePad) && sprite.Length == size.Width * size.Height * 4,
                $"The wrist button {slot} sprite has the button size plus the outline pad");
            int differ = 0, total = 0;
            for (int y = padded.Top; y < padded.Bottom; y++)
                for (int x = padded.Left; x < padded.Right; x++)
                {
                    int o = (y * pw + x) * 4, s = ((y - b.Y + WristMenu.OutlinePad) * size.Width + x - b.X + WristMenu.OutlinePad) * 4;
                    total++;
                    for (int c = 0; c < 4; c++) if (Math.Abs(transparent[o + c] - sprite[s + c]) > 1) { differ++; break; }
                }
            Check(differ == 0, $"The wrist button {slot} sprite matches the full render within one level ({differ} of {total} pixels differ more)");

            bool ringSolid = false, ringClear = true;
            var noOutline = WristMenu.RenderButton(active, layout, slot, null, false, default);
            for (int y = 0; y < size.Height; y++)
                for (int x = 0; x < size.Width; x++)
                {
                    if (x >= 2 && x < size.Width - 2 && y >= 2 && y < size.Height - 2) continue; // outer ring: only the outline reaches it (the fill bleeds one antialiased pixel past the button)
                    if (sprite[(y * size.Width + x) * 4 + 3] != 0) ringSolid = true;
                    if (noOutline[(y * size.Width + x) * 4 + 3] != 0) ringClear = false;
                }
            Check(ringClear, $"The wrist button {slot} sprite without the outline has a transparent pad ring");
            Check(ringSolid == (slot == selected), $"The wrist button {slot} sprite has outline pixels in its pad ring only when it is selected");
        }

        var pose = WristMenu.ButtonPose(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero), .16f, plain, layout);
        var highlight = WristMenu.HighlightPose(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero), .16f, plain, layout);
        Check(pose.TX == highlight.TX && pose.TY == highlight.TY && MathF.Abs(pose.TZ - .0002f) < 1e-9f, "The wrist button sprite sits at the highlight's x and y, .0002 in front of the panel");
    }

    private static void TestWristSharedTextures()
    {
        using var textures = DashboardTexture.TryCreate(-1, 64, 64);
        if (textures is null) return; // no GPU: nothing to check
        var big = new byte[64 * 64 * 4];
        var small = new byte[32 * 16 * 4];
        nint first = textures.Upload(big, 64, 64), second = textures.Upload(big, 64, 64);
        Check(first != 0 && second != 0 && first != second, "Shared wrist textures: two uploads of one size alternate between two textures");
        nint other = textures.Upload(small, 32, 16);
        Check(other != 0 && other != first && other != second, "Shared wrist textures: another size gets its own texture");
        nint again = textures.Upload(big, 64, 64);
        Check(again == first || again == second, "Shared wrist textures: a further upload of the first size reuses one of its two textures");
        bool threw = false;
        try { textures.Upload(small, 64, 64); } catch (ArgumentException) { threw = true; }
        Check(threw, "Shared wrist textures: a buffer of the wrong length throws");
    }
}
