// Program: self-test checks for the Soft glass wrist menu look (paint limits, the one selected (lit) look and its cloud pattern, the frame-only overlay and the panel without frames, hover highlight, panel shape, label contrast and font).
using System.Drawing.Text;

internal static partial class Program
{
    /// <summary>Accents the lit look is tested with: the default, white, grey, yellow, cyan, red, a dark one, a light one, blue and green.</summary>
    private static readonly int[] WristLookAccents = [InterfaceStyle.DefaultAccentRgb, 0xFFFFFF, 0x808080, 0xFFFF00, 0x00E5FF, 0xFF2A2A, 0x202040, 0xFFB0E0, 0x0000FF, 0x00FF00];

    private static void TestWristLook(SelfTestContext ctx)
    {
        TestWristLookEditor(ctx);
        TestWristLookFrame(ctx);
        Check(2 * WristMenu.OutlinePad <= WristMenu.Gap, "Two outline pads fit in the gap between wrist buttons, so neighbouring glows never overlap");

        var layout = WristLayout.All;
        int selected = WristMenu.SelectedSlot(TeleportMode.SpaceDrag, layout);
        int plain = layout.Items.First(i => i != selected && layout.Entries[i].Toggle is null);
        bool PadRingPainted(byte[] sprite, Size size)
        {
            int pad = WristMenu.OutlinePad;
            for (int y = 0; y < size.Height; y++)
                for (int x = 0; x < size.Width; x++)
                    if ((x < pad || x >= size.Width - pad || y < pad || y >= size.Height - pad) && sprite[(y * size.Width + x) * 4 + 3] != 0) return true;
            return false;
        }
        var plainSize = WristMenu.ButtonTextureSize(layout, plain);
        var selectedSize = WristMenu.ButtonTextureSize(layout, selected);
        Check(!PadRingPainted(WristMenu.RenderButton(TeleportMode.SpaceDrag, layout, plain, null, true, default), plainSize),
            "An idle wrist button paints nothing in the pad ring around it");
        Check(PadRingPainted(WristMenu.RenderButton(TeleportMode.SpaceDrag, layout, selected, null, true, default), selectedSize),
            "A selected wrist button paints its glow into the pad ring");
        Check(!PadRingPainted(WristMenu.RenderButton(TeleportMode.SpaceDrag, layout, selected, null, false, default), selectedSize),
            "Without the outline a selected wrist button also stays inside its bounds");

        // Toggles: on and off differ with the outline in the panel.
        var toggleLayout = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", "toggle:IdleBobbing", "toggle:NextWall", null], 3, 2);
        var on = new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing), null);
        var off = new WristToggleState(0, null);
        Check(!WristMenu.Render(TeleportMode.Flight, toggleLayout, null, true, on).SequenceEqual(WristMenu.Render(TeleportMode.Flight, toggleLayout, null, true, off)),
            "A toggle that is on differs from off when the outline is drawn into the panel");
        var size = toggleLayout.Bounds(3).Size;
        var frameTexture = WristMenu.RenderSelectedOutline(size);
        Check(frameTexture.Length == (size.Width + 2 * WristMenu.OutlinePad) * (size.Height + 2 * WristMenu.OutlinePad) * 4,
            "The selected frame texture has the size of the button plus the pad");

        // The one selected look: the whole face lights up for the selected mode and for a toggle that is on; every other face is plain. Probe a pixel left of the label.
        int idleBit = WristToggleState.Bit(WristToggle.IdleBobbing);
        int pad = WristMenu.OutlinePad;
        static Color PixelOf(byte[] pixels, int width, int x, int y) { int i = (y * width + x) * 4; return Color.FromArgb(pixels[i + 3], pixels[i], pixels[i + 1], pixels[i + 2]); }
        static bool Between(Color c, Color a, Color b) =>
            c.R >= Math.Min(a.R, b.R) - 2 && c.R <= Math.Max(a.R, b.R) + 2 && c.G >= Math.Min(a.G, b.G) - 2 && c.G <= Math.Max(a.G, b.G) + 2 &&
            c.B >= Math.Min(a.B, b.B) - 2 && c.B <= Math.Max(a.B, b.B) + 2;
        Color Probe(byte[] sprite, WristLayout probed, int slot)
        {
            var spriteSize = WristMenu.ButtonTextureSize(probed, slot);
            return PixelOf(sprite, spriteSize.Width, pad + WristMenu.FaceInset + 4, spriteSize.Height / 2);
        }
        bool IsLit(Color c) => c.A == 255 && Between(c, WristMenu.LitStart, WristMenu.LitEnd) && !Between(c, WristMenu.FaceTop, WristMenu.FaceBottom);
        bool IsPlain(Color c) => c.A == 255 && Between(c, WristMenu.FaceTop, WristMenu.FaceBottom) && !Between(c, WristMenu.LitStart, WristMenu.LitEnd);
        Check(IsPlain(Probe(WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 3, null, true, off), toggleLayout, 3)) &&
            IsLit(Probe(WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 3, null, true, on), toggleLayout, 3)),
            "An off wrist toggle is a plain idle face, an on one is filled with the lit accent face");
        Check(IsLit(Probe(WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 1, null, true, default), toggleLayout, 1)) &&
            IsPlain(Probe(WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 0, null, true, default), toggleLayout, 0)) &&
            IsPlain(Probe(WristMenu.RenderButton(null, toggleLayout, 1, null, true, default), toggleLayout, 1)),
            "The sprite of the selected mode button is lit like a toggle that is on; a mode that is not selected is a plain face");
        var greyedOn = new WristToggleState(idleBit, null, idleBit);
        var greyedProbe = Probe(WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 3, null, true, greyedOn), toggleLayout, 3);
        Check(!IsLit(greyedProbe) && Between(greyedProbe, WristMenu.UnavailableFace, WristMenu.UnavailableFace) &&
            WristMenu.Render(TeleportMode.Flight, toggleLayout, null, true, greyedOn).SequenceEqual(WristMenu.Render(TeleportMode.Flight, toggleLayout, null, true, new WristToggleState(0, null, idleBit))),
            "An unavailable wrist toggle with its on bit set is not lit (it looks the same as one that is off)");
        var litSprite = WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 3, null, true, on);
        var overlayPixel = PixelOf(frameTexture, size.Width + 2 * pad, pad + WristMenu.FaceInset + 4, (size.Height + 2 * pad) / 2);
        Check(overlayPixel.A == 0 && IsLit(Probe(litSprite, toggleLayout, 3)),
            "The overlay texture of a selected button is clear inside the ring (the lit face is in the panel sprite)");

        // Overlay mode (outline not drawn into the panel): a selected button an overlay covers is lit with its label in the panel, only its frame is left to the overlay; an off toggle and a plain mode keep their idle look.
        static bool AnyBright(byte[] pixels, int width, Rectangle area)
        {
            for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                {
                    int i = (y * width + x) * 4;
                    if (pixels[i + 3] != 0 && (pixels[i] > 0x90 || pixels[i + 1] > 0x90 || pixels[i + 2] > 0x90)) return true;
                }
            return false;
        }
        static int InkPixels(byte[] pixels, int width, Rectangle area, Color ink)
        {
            int count = 0;
            for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                {
                    int i = (y * width + x) * 4;
                    if (pixels[i + 3] == 255 && Math.Abs(pixels[i] - ink.R) <= 16 && Math.Abs(pixels[i + 1] - ink.G) <= 16 && Math.Abs(pixels[i + 2] - ink.B) <= 16) count++;
                }
            return count;
        }
        Rectangle Inner(WristLayout inner, int slot) => Rectangle.Inflate(inner.Bounds(slot), -(WristMenu.FaceInset + 6), -(WristMenu.FaceInset + 6));
        int panelWidth = toggleLayout.TextureWidth;
        var overlayPanel = WristMenu.Render(TeleportMode.Flight, toggleLayout, null, false, on);
        Check(InkPixels(overlayPanel, panelWidth, Inner(toggleLayout, 3), WristMenu.LitLabel) > 0 && InkPixels(overlayPanel, panelWidth, Inner(toggleLayout, 1), WristMenu.LitLabel) > 0 &&
            IsLit(PixelOf(overlayPanel, panelWidth, toggleLayout.Bounds(3).X + WristMenu.FaceInset + 4, toggleLayout.Bounds(3).Y + toggleLayout.Bounds(3).Height / 2)) &&
            IsLit(PixelOf(overlayPanel, panelWidth, toggleLayout.Bounds(1).X + WristMenu.FaceInset + 4, toggleLayout.Bounds(1).Y + toggleLayout.Bounds(1).Height / 2)) &&
            AnyBright(overlayPanel, panelWidth, Inner(toggleLayout, 0)) && AnyBright(overlayPanel, panelWidth, Inner(toggleLayout, 2)),
            "With the outline as an overlay the panel paints the lit face and label of the selected mode and of a toggle that is on (only the frame is the overlay's); other buttons keep their look");
        Check(AnyBright(WristMenu.Render(TeleportMode.Flight, toggleLayout, null, false, off), panelWidth, Inner(toggleLayout, 3)) &&
            IsPlain(PixelOf(WristMenu.Render(TeleportMode.Flight, toggleLayout, null, false, off), panelWidth, toggleLayout.Bounds(3).X + WristMenu.FaceInset + 4, toggleLayout.Bounds(3).Y + toggleLayout.Bounds(3).Height / 2)),
            "An off toggle keeps its idle face and label in overlay mode");
        var coveredSprite = WristMenu.RenderButton(TeleportMode.Flight, toggleLayout, 3, null, false, on);
        Check(InkPixels(coveredSprite, WristMenu.ButtonTextureSize(toggleLayout, 3).Width,
                Rectangle.Inflate(new Rectangle(pad, pad, size.Width, size.Height), -(WristMenu.FaceInset + 6), -(WristMenu.FaceInset + 6)), WristMenu.LitLabel) > 0 &&
            IsLit(Probe(coveredSprite, toggleLayout, 3)),
            "The sprite of a covered button is the lit face with its label (the frame is the overlay's)");

        // More selected buttons than overlays: the extra one is drawn lit, with its label, into the panel.
        var crowd = WristLayout.Create(["Flight", "toggle:IdleBobbing", "toggle:FloorBounce", "toggle:CeilingBounce", "toggle:Walls", "toggle:Boundaries", "toggle:Australian", null], 4, 2);
        var crowdOn = new WristToggleState(idleBit | WristToggleState.Bit(WristToggle.FloorBounce) | WristToggleState.Bit(WristToggle.CeilingBounce) | WristToggleState.Bit(WristToggle.Walls) |
            WristToggleState.Bit(WristToggle.Boundaries) | WristToggleState.Bit(WristToggle.Australian), null);
        var crowdSlots = new int[WristLayout.MaxOutlines];
        int crowdCount = WristMenu.SelectedSlots(crowdSlots, TeleportMode.Flight, crowd, null, crowdOn);
        var crowdPanel = WristMenu.Render(TeleportMode.Flight, crowd, null, false, crowdOn);
        int crowdWidth = crowd.TextureWidth;
        // Just below the face of a bottom row button the glow of its frame shows: in the panel only when the button is not covered by an overlay.
        var crowdFramed = WristMenu.Render(TeleportMode.Flight, crowd, null, true, crowdOn);
        bool GlowInPanel(int slot)
        {
            var bounds = crowd.Bounds(slot);
            int glowX = bounds.X + bounds.Width / 2, glowY = bounds.Bottom - WristMenu.FaceInset + 2;
            return PixelOf(crowdPanel, crowdWidth, glowX, glowY) == PixelOf(crowdFramed, crowdWidth, glowX, glowY);
        }
        Check(crowdCount == WristLayout.MaxOutlines && !crowdSlots.Contains(6) &&
            IsLit(PixelOf(crowdPanel, crowdWidth, crowd.Bounds(6).X + WristMenu.FaceInset + 4, crowd.Bounds(6).Y + crowd.Bounds(6).Height / 2)) &&
            InkPixels(crowdPanel, crowdWidth, Inner(crowd, 6), WristMenu.LitLabel) > 0 &&
            InkPixels(crowdPanel, crowdWidth, Inner(crowd, 5), WristMenu.LitLabel) > 0 && IsLit(PixelOf(crowdPanel, crowdWidth, crowd.Bounds(5).X + WristMenu.FaceInset + 4, crowd.Bounds(5).Y + crowd.Bounds(5).Height / 2)) &&
            GlowInPanel(6) && !GlowInPanel(5),
            "With more selected buttons than overlays the extra one is drawn lit with its label and its frame into the panel; the covered ones are lit with their label but their frame is left to the overlay");

        // Hover highlight: transparent at the rounded corners of the face, painted along the top edge of the face.
        var button = layout.Bounds(plain).Size;
        var highlight = WristMenu.RenderHighlight(button);
        int Alpha(byte[] pixels, int width, int x, int y) => pixels[(y * width + x) * 4 + 3];
        Check(highlight.Length == button.Width * button.Height * 4 &&
            Alpha(highlight, button.Width, 0, 0) == 0 && Alpha(highlight, button.Width, button.Width - 1, button.Height - 1) == 0 &&
            Alpha(highlight, button.Width, WristMenu.FaceInset, WristMenu.FaceInset) == 0 && Alpha(highlight, button.Width, button.Width - 1 - WristMenu.FaceInset, button.Height - 1 - WristMenu.FaceInset) == 0 &&
            Alpha(highlight, button.Width, button.Width / 2, button.Height / 2) > 0 &&
            Alpha(highlight, button.Width, button.Width / 2, WristMenu.FaceInset + 1) > 2 * Alpha(highlight, button.Width, button.Width / 2, button.Height / 2),
            "The hover highlight is clear at the corners of the face (outside the rounding), filled in the middle and has a stronger border line along the top edge of the face");

        // Panel: clear corners, the edge stays in the outer 9 pixels, the background is one colour per row.
        var panel = WristMenu.Render(TeleportMode.SpaceDrag, layout);
        int w = layout.TextureWidth, h = layout.TextureHeight;
        var first = layout.Bounds(layout.Items.First(i => i != selected && layout.Bounds(i).X == WristMenu.Margin));
        int row = first.Y + first.Height / 2, gapX = first.Right + WristMenu.Gap / 2;
        bool rowSame = true;
        for (int x = WristMenu.PanelPaintZone; x <= first.X - 1; x++)
            rowSame &= panel.AsSpan((row * w + x) * 4, 4).SequenceEqual(panel.AsSpan((row * w + gapX) * 4, 4));
        Check(Alpha(panel, w, 0, 0) == 0 && Alpha(panel, w, w - 1, h - 1) == 0 && Alpha(panel, w, w - 1, 0) == 0 && Alpha(panel, w, 0, h - 1) == 0 &&
            Alpha(panel, w, w / 2, 4) > 0 && rowSame,
            "The panel has clear corners and its edge stays within 9 pixels of the border of the texture (the row colour is the same from x = 9 to the gaps)");

        // Label contrast (WCAG) on the idle and lit faces for several accents; the accent is restored afterwards.
        static double Linear(int value) { double s = value / 255.0; return s <= .03928 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        static double Contrast(Color a, Color b) { double l1 = Luminance(a), l2 = Luminance(b); return (Math.Max(l1, l2) + .05) / (Math.Min(l1, l2) + .05); }
        double worst = double.MaxValue, worstLit = double.MaxValue;
        string worstAccent = "", worstLitAccent = "";
        try
        {
            foreach (int accent in WristLookAccents)
            {
                InterfaceStyle.SetAccent(accent);
                foreach (var face in new[] { WristMenu.FaceTop, WristMenu.FaceBottom })
                {
                    double ratio = Contrast(WristMenu.LabelColor, face);
                    if (ratio < worst) { worst = ratio; worstAccent = accent.ToString("X6"); }
                }
                // Start, middle and end of the gradient and the points between (the lowest contrast can lie in the middle).
                foreach (var litFace in new[] { WristMenu.LitStart, WristMenu.LitAt(.5f), WristMenu.LitEnd }.Concat(Enumerable.Range(0, 9).Select(step => WristMenu.LitAt(step / 8f))))
                {
                    double ratio = Contrast(WristMenu.LitLabel, litFace);
                    if (ratio < worstLit) { worstLit = ratio; worstLitAccent = accent.ToString("X6"); }
                }
            }
        }
        finally { InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); }
        Check(worst >= WristMenu.LabelContrastMin, $"The wrist label reaches contrast 4.5 on idle faces for every tested accent (worst {worst:0.00} at {worstAccent})");
        Check(worstLit >= WristMenu.LabelContrastMin, $"The label of a lit wrist button reaches contrast 4.5 at the start, the middle and the end of the lit gradient for every tested accent (worst {worstLit:0.00} at {worstLitAccent})");
        Check(Contrast(WristMenu.UnavailableLabel, WristMenu.UnavailableFace) >= 3, "The label of an unavailable wrist toggle reaches contrast 3");

        using var installed = new InstalledFontCollection();
        Check(installed.Families.Any(family => family.Name == WristMenu.LabelFontFamily), "The wrist label font family is installed");
    }

    /// <summary>The selected frame as its own overlay (ring and glow only), the panel without frames, and the cloud pattern of the lit face.</summary>
    private static void TestWristLookFrame(SelfTestContext ctx)
    {
        int pad = WristMenu.OutlinePad, inset = WristMenu.FaceInset;
        var layout = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", "toggle:IdleBobbing", "toggle:NextWall", null], 3, 2);
        const int flySlot = 1, idleSlot = 0;
        static Color At(byte[] pixels, int width, int x, int y) { int i = (y * width + x) * 4; return Color.FromArgb(pixels[i + 3], pixels[i], pixels[i + 1], pixels[i + 2]); }
        static int Gap(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

        try
        {
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);

            // The overlay texture is the frame only: clear well inside the ring, a clearly visible accent coloured ring on the face edge, glow outside the face.
            var button = layout.Bounds(flySlot).Size;
            int width = button.Width + 2 * pad, height = button.Height + 2 * pad;
            var frame = WristMenu.RenderSelectedOutline(button);
            float left = pad + inset, top = pad + inset, right = width - pad - inset, bottom = height - pad - inset;
            const float faceRadius = 16, ringWidth = 3; // the face rounding and the ring width of the style block
            // How far a pixel centre lies inside the rounded face (negative outside it).
            float DepthInside(int x, int y)
            {
                float px = x + .5f - (left + right) / 2, py = y + .5f - (top + bottom) / 2;
                float qx = MathF.Abs(px) - ((right - left) / 2 - faceRadius), qy = MathF.Abs(py) - ((bottom - top) / 2 - faceRadius);
                float outside = MathF.Sqrt(MathF.Pow(MathF.Max(qx, 0), 2) + MathF.Pow(MathF.Max(qy, 0), 2)) + MathF.Min(MathF.Max(qx, qy), 0) - faceRadius;
                return -outside;
            }
            bool clearInside = true;
            int deepPixels = 0, glowPixels = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float depth = DepthInside(x, y);
                    byte alpha = frame[(y * width + x) * 4 + 3];
                    if (depth >= ringWidth + 2) { deepPixels++; if (alpha != 0) clearInside = false; }
                    else if (depth < 0 && alpha > 0) glowPixels++;
                }
            var ringPixel = At(frame, width, width / 2, (int)top + 1);
            var ringColour = InterfaceStyle.Blend(InterfaceStyle.Accent, Color.White, .35f);
            Check(clearInside && deepPixels > 1000 && ringPixel.A > 200 && Gap(ringPixel, ringColour) <= 8 && glowPixels > 100 && At(frame, width, width / 2, (int)top - 2).A > 0 && At(frame, width, 0, 0).A == 0,
                "The selected frame texture is only the ring and the glow: every pixel well inside the ring is clear, the ring on the face edge is visible and accent coloured, and the glow lies outside the face");

            // The panel without frames shows the lit face and the label of the covered buttons; the face is the same as in the panel with frames.
            int onBits = WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.IdleBobbing);
            var on = new WristToggleState(onBits, "Cancel");
            var noFrames = WristMenu.Render(TeleportMode.Flight, layout, null, false, on);
            var withFrames = WristMenu.Render(TeleportMode.Flight, layout, null, true, on);
            int panelWidth = layout.TextureWidth;
            var flyBounds = layout.Bounds(flySlot);
            var facePoint = new Point(flyBounds.X + inset + 14, flyBounds.Y + inset + 8);
            var facePixel = At(noFrames, panelWidth, facePoint.X, facePoint.Y);
            bool lit = facePixel.A == 255 && Gap(facePixel, WristMenu.FaceTop) > 20 && Gap(facePixel, WristMenu.FaceBottom) > 20 &&
                facePixel.B >= Math.Min(WristMenu.LitStart.B, WristMenu.LitEnd.B) - 2 && facePixel.B <= Math.Max(WristMenu.LitStart.B, WristMenu.LitEnd.B) + 2;
            var otherLabel = WristMenu.Render(TeleportMode.Flight, layout, null, false, new WristToggleState(onBits, "Remove walls"));
            Check(lit && At(withFrames, panelWidth, facePoint.X, facePoint.Y) == facePixel && !noFrames.SequenceEqual(otherLabel),
                "In the panel without frames a covered selected button shows the lit face colour (not the idle face) and its label (the panel changes when only that label changes)");

            // Invariant: the panel without frames plus the frame overlays on top (alpha blended at the button position minus the pad) looks like the panel with frames.
            var slots = new int[WristLayout.MaxOutlines];
            int count = WristMenu.SelectedSlots(slots, TeleportMode.Flight, layout, null, on);
            var blended = (byte[])noFrames.Clone();
            for (int i = 0; i < count; i++)
            {
                var bounds = layout.Bounds(slots[i]);
                var overlay = WristMenu.RenderSelectedOutline(bounds.Size);
                int overlayWidth = bounds.Width + 2 * pad;
                for (int oy = 0; oy < bounds.Height + 2 * pad; oy++)
                    for (int ox = 0; ox < overlayWidth; ox++)
                    {
                        int o = (oy * overlayWidth + ox) * 4, p = ((bounds.Y - pad + oy) * panelWidth + bounds.X - pad + ox) * 4;
                        float overlayAlpha = overlay[o + 3] / 255f, panelAlpha = blended[p + 3] / 255f, outAlpha = overlayAlpha + panelAlpha * (1 - overlayAlpha);
                        if (overlayAlpha == 0 || outAlpha == 0) continue;
                        for (int c = 0; c < 3; c++)
                            blended[p + c] = (byte)MathF.Round((overlay[o + c] * overlayAlpha + blended[p + c] * panelAlpha * (1 - overlayAlpha)) / outAlpha);
                        blended[p + 3] = (byte)MathF.Round(outAlpha * 255);
                    }
            }
            int worstGap = 0;
            for (int i = 0; i < blended.Length; i++) worstGap = Math.Max(worstGap, Math.Abs(blended[i] - withFrames[i]));
            // Measured: the largest difference is 7 levels, only in the glow (mostly the red channel of the accent). GDI+ paints the six stacked glow strokes one after the other onto the panel and rounds
            // every faint stroke to 8 bits there; the overlay stacks them on a clear background and is blended once. The ring, the faces and the labels match to 1 level. A missing ring or glow would be off by tens of levels.
            const int blendTolerance = 8;
            Check(count == 3 && worstGap <= blendTolerance,
                $"The panel without frames with the frame overlays blended on top looks like the panel with frames (largest channel difference {worstGap} of {blendTolerance} allowed)");

            // The lit face is a cloud pattern: every pixel of the face lies between the lit start and end, it changes along x and along y, and the end is the accent turned slightly toward pink.
            var sprite = WristMenu.RenderButton(TeleportMode.Flight, layout, flySlot, null, true, default);
            var spriteWidth = WristMenu.ButtonTextureSize(layout, flySlot).Width;
            int faceLeft = (int)left + 14, faceRight = (int)right - 15, faceTop = (int)top + 8, faceBottom = (int)bottom - 9;
            bool inRange = true, changesX = false, changesY = false;
            // Only the top and bottom rows of the face are probed (the label sits between them); the faint top light may lift a pixel a few levels.
            foreach (int y in new[] { faceTop, faceBottom })
                for (int x = faceLeft; x <= faceRight; x += 2)
                {
                    var pixel = At(sprite, spriteWidth, x, y);
                    if (!(pixel.A == 255 && pixel.R >= Math.Min(WristMenu.LitStart.R, WristMenu.LitEnd.R) - 8 && pixel.R <= Math.Max(WristMenu.LitStart.R, WristMenu.LitEnd.R) + 8 &&
                        pixel.G >= Math.Min(WristMenu.LitStart.G, WristMenu.LitEnd.G) - 8 && pixel.G <= Math.Max(WristMenu.LitStart.G, WristMenu.LitEnd.G) + 8 &&
                        pixel.B >= Math.Min(WristMenu.LitStart.B, WristMenu.LitEnd.B) - 8 && pixel.B <= Math.Max(WristMenu.LitStart.B, WristMenu.LitEnd.B) + 8)) inRange = false;
                    if (Gap(pixel, At(sprite, spriteWidth, faceLeft, y)) >= 6) changesX = true;
                    if (Gap(pixel, At(sprite, spriteWidth, x, y == faceTop ? faceBottom : faceTop)) >= 6) changesY = true;
                }
            float startHue = WristMenu.LitStart.GetHue(), endHue = WristMenu.LitEnd.GetHue();
            // The drops are big soft clouds: one button shows a change across its face, not always along both axes (the pattern itself is checked in the LitPattern topic).
            Check(inRange && (changesX || changesY) && endHue > startHue + 15 && endHue < 330 && endHue - startHue < 45,
                $"The lit face is a cloud pattern between start and end (in range {inRange}, changes along x {changesX} or y {changesY}) and with the default purple accent it ends pinkish: hue {startHue:0} to {endHue:0}, a slight turn of under 45 degrees, below 330");
            bool hueOk = true;
            string hueWorst = "";
            foreach (int accent in WristLookAccents)
            {
                InterfaceStyle.SetAccent(accent);
                if (Color.FromArgb(0xFF, (accent >> 16) & 0xFF, (accent >> 8) & 0xFF, accent & 0xFF).GetSaturation() < .5f) continue; // white and grey have no hue to turn
                float shift = (WristMenu.LitEnd.GetHue() - WristMenu.LitStart.GetHue() + 360) % 360;
                if (shift < 18 || shift > 38) { hueOk = false; hueWorst = $"{accent:X6}: {shift:0}"; }
            }
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            Check(hueOk, $"For every coloured accent the end of the lit gradient is the accent's hue turned the same slight amount toward the next colour ({hueWorst})");

            // An idle button has no horizontal colour change (left and right pixel at the same height, away from the label and the edge); a lit one has.
            var idleSprite = WristMenu.RenderButton(TeleportMode.Flight, layout, idleSlot, null, true, default);
            int idleWidth = WristMenu.ButtonTextureSize(layout, idleSlot).Width;
            int idleRight = idleWidth - pad - inset - 21;
            Check(At(idleSprite, idleWidth, (int)left + 20, faceTop) == At(idleSprite, idleWidth, idleRight, faceTop) && At(idleSprite, idleWidth, (int)left + 20, faceTop).A == 255 &&
                At(idleSprite, idleWidth, (int)left + 20, faceBottom) == At(idleSprite, idleWidth, idleRight, faceBottom),
                "An idle wrist button has no horizontal colour change: left and right pixel at the same height are equal");
        }
        finally { InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); }
    }

    /// <summary>The layout editor paints the menu's own Soft glass look in miniature: accent, rounded corners, dimmed dragged-away card.</summary>
    private static void TestWristLookEditor(SelfTestContext ctx)
    {
        var editor = ctx.WristPage with { WristLayoutOpen = true, WristColumns = 4, WristRows = 2, WristDrag = null,
            WristSlots = ["Flight", "toggle:Walls", null, null, null, null, null, null] };
        static Bitmap Shot(PanelState state)
        {
            using var shot = new DashboardPanel();
            shot.Render(state);
            return new Bitmap(shot.Frame);
        }
        static bool Differ(Bitmap a, Bitmap b, Rectangle area)
        {
            for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                    if (a.GetPixel(x, y) != b.GetPixel(x, y)) return true;
            return false;
        }
        var picture = DashboardPanel.WristPicture(4, 2);
        var modeCell = DashboardPanel.WristPictureCell(0, 4, 2);
        using var normal = Shot(editor);

        bool accentChanged;
        try
        {
            // The panel takes the accent from the state (play space center colour) when it renders.
            using var green = Shot(editor with { PlaySpaceCenterColor = 0x00C000 });
            accentChanged = Differ(normal, green, picture);
        }
        finally { InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); }
        Check(accentChanged, "The layout editor's menu picture follows the accent colour");

        // The face starts FaceInset texture pixels inside the cell. Its corner pixel is outside the rounding (panel colour, like the cell's own corner), the middle of its top edge is painted.
        float pictureScale = DashboardPanel.WristPictureScale(4, 2);
        int faceInset = (int)Math.Round(WristMenu.FaceInset * pictureScale);
        // The face rounding radius is 16 texture pixels: where the arc ends on the top edge the face is painted and differs from the corner (a radius collapsing to 0 would fail).
        int faceRadius = (int)Math.Round(16 * pictureScale);
        var cornerPixel = normal.GetPixel(modeCell.X + faceInset, modeCell.Y + faceInset);
        Check(cornerPixel == normal.GetPixel(modeCell.X, modeCell.Y + faceInset) &&
            normal.GetPixel(modeCell.X + modeCell.Width / 2, modeCell.Y + faceInset + 1) != normal.GetPixel(modeCell.X + modeCell.Width / 2, modeCell.Y) &&
            normal.GetPixel(modeCell.X + faceInset + faceRadius, modeCell.Y + faceInset + 1) != cornerPixel,
            "A placed button in the layout editor has the menu's rounded shape (the corner of its face shows the panel, the middle of its top edge the button)");

        var card = DashboardPanel.WristEditorGeometryFor(4, 2).Card(0, 0);
        string firstKey = DashboardPanel.WristPalette(editor)[0].Key;
        using var dragged = Shot(editor with { WristDrag = new WristDragState(firstKey, -1, new Point(300, 560), true) });
        Check(Differ(normal, dragged, card), "A list card that is dragged away looks dimmed in the layout editor");
    }
}
