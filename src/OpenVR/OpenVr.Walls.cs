// OpenVR overlays: walls, play-space center marker, floor, ceiling and gimmick surface grids, and the edge-faded grid images (one for walls, one for the flat grids: floor, ceiling, gimmick surface).
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{
    private const float BoundaryGridWidth = 16f;
    private ulong ceilingGrid, ceilingGridBack;
    private bool ceilingGridVisible, ceilingGridBackVisible;
    private float ceilingGridHeight = float.NaN;

    private readonly ulong[] wallGrids = new ulong[10];
    private readonly bool[] wallGridVisible = new bool[10];
    private readonly ulong[] wallGridBack = new ulong[10];
    private readonly bool[] wallGridBackVisible = new bool[10];

    /// <summary>Draws up to four wall grids (and the preview of the one being placed). <paramref name="second"/> picks Spiderman mode's own set of overlays, so both lists can show together.</summary>
    public void ShowWalls(IReadOnlyList<DragWall> walls, float opacity, DragWall? preview = null, bool second = false)
    {
        for (int slot = 0; slot < 5; slot++)
        {
            int i = slot + (second ? 5 : 0);
            bool previewSlot = slot == 4;
            DragWall? grid = previewSlot ? preview : slot < walls.Count ? walls[slot] : null;
            if (opacity <= 0 || grid is not DragWall wall)
            {
                if (wallGrids[i] != 0) SetAimVisible(wallGrids[i], ref wallGridVisible[i], false);
                if (wallGridBack[i] != 0) SetAimVisible(wallGridBack[i], ref wallGridBackVisible[i], false);
                continue;
            }
            if (wallGrids[i] == 0)
            {
                (wallGrids[i], wallGridBack[i]) = CreateGridPair($".wall-{i}", $"Wall {i + 1}", $".wall-back-{i}", $"Wall {i + 1} reverse", WallGridColor, WallGridPixels.Value);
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

    internal const int GridSize = 1024;

    internal static readonly Color WallGridColor = Color.FromArgb(130, 210, 255);
    internal static readonly Color FloorGridColor = Color.FromArgb(110, 255, 140);
    internal static readonly Color CeilingGridColor = Color.FromArgb(255, 165, 60);

    /// <summary>The plain grid image (1 px white lines), built once (read-only). No overlay shows it as it is: the wall image and the flat image (floor, ceiling, gimmick surface) are edge-faded copies of it. The overlay tint gives the color.</summary>
    internal static readonly Lazy<byte[]> GridPixels = new(() =>
    {
        const int size = GridSize;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            if (x % 32 != 0 && y % 32 != 0 && x != size - 1 && y != size - 1) continue;
            int index = (y * size + x) * 4;
            pixels[index] = 255;
            pixels[index + 1] = 255;
            pixels[index + 2] = 255;
            pixels[index + 3] = 210;
        }
        return pixels;
    });

    /// <summary>Width of the edge fade in pixels: 192 of 1024 = 3 m of the 16 m grid = 18.75 % = six grid cells.</summary>
    internal const int GridFadePixels = 192;

    /// <summary>Smooth fade from 0 on the edge pixel to 1 at <see cref="GridFadePixels"/> pixels in (smoothstep). <paramref name="distance"/> is the pixel distance to an edge.</summary>
    internal static float GridFade(int distance)
    {
        float t = Math.Clamp(distance / (float)GridFadePixels, 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The grid image for walls: fades out at the left, right and top edges; the bottom edge stands on the floor and stays sharp. Built once.</summary>
    internal static readonly Lazy<byte[]> WallGridPixels = new(() => FadedGrid(fadeBottom: false));

    /// <summary>The grid image for the flat grids (floor, ceiling, gimmick surface): fades out at all four edges. Built once.</summary>
    internal static readonly Lazy<byte[]> FlatGridPixels = new(() => FadedGrid(fadeBottom: true));

    /// <summary>A copy of the plain grid with only the alpha scaled toward the edges (RGB untouched, straight alpha).</summary>
    private static byte[] FadedGrid(bool fadeBottom)
    {
        const int size = GridSize;
        var pixels = (byte[])GridPixels.Value.Clone();
        for (int y = 0; y < size; y++)
        {
            float rowFade = GridFade(fadeBottom ? Math.Min(y, size - 1 - y) : y);
            for (int x = 0; x < size; x++)
            {
                int index = (y * size + x) * 4 + 3;
                if (pixels[index] == 0) continue;
                pixels[index] = (byte)MathF.Round(pixels[index] * GridFade(Math.Min(x, size - 1 - x)) * rowFade);
            }
        }
        return pixels;
    }

    private void UploadGrid(ulong handle, byte[] pixels)
    {
        UploadAimTexture(handle, pixels, GridSize, GridSize);
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(handle, BoundaryGridWidth), "Size guide grid");
    }

    private void DestroyOverlay(ulong handle)
    {
        if (handle != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(handle);
    }

    /// <summary>Creates a grid overlay with its image; destroys it again if a step fails, so no half-made overlay is kept.</summary>
    private ulong CreateGridOverlay(string suffix, string label, Color color, byte[] pixels)
    {
        ulong handle = CreateAimOverlay(suffix, label);
        try { UploadGrid(handle, pixels); Tint(handle, color); }
        catch { DestroyOverlay(handle); throw; }
        return handle;
    }

    /// <summary>Creates a grid and its reverse side as one step: both exist or neither does (the caller assigns the fields only on success).</summary>
    private (ulong Front, ulong Back) CreateGridPair(string suffix, string label, string backSuffix, string backLabel, Color color, byte[] pixels)
    {
        ulong front = CreateGridOverlay(suffix, label, color, pixels);
        try { return (front, CreateGridOverlay(backSuffix, backLabel, color, pixels)); }
        catch { DestroyOverlay(front); throw; }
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
            ulong created = CreateAimOverlay(".play-space-center", "Play space center");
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
            try { UploadAimTexture(created, pixels, size, size); }
            catch { DestroyOverlay(created); throw; }
            centerMarker = created;
            centerMarkerWidth = 0;
            centerMarkerColor = centerMarkerTransparency = -1;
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
            floorGrid = CreateGridOverlay(".boundary-floor", "Floor boundary", FloorGridColor, FlatGridPixels.Value);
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
            (ceilingGrid, ceilingGridBack) = CreateGridPair(".ceiling", "Ceiling height preview", ".ceiling-back", "Ceiling reverse", CeilingGridColor, FlatGridPixels.Value);
            ceilingGridHeight = float.NaN;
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
    private ulong surfaceGrid, surfaceGridBack;
    private bool surfaceGridVisible, surfaceGridBackVisible;
    private float surfaceGridHeight = float.NaN;

    /// <summary>Australian mode's surface (the ceiling plane the user stands on): a horizontal grid of its own, so Space Drag's ceiling can show beside it. Null hides it.</summary>
    public void ShowSurface(float? height)
    {
        if (height is not float level)
        {
            if (surfaceGrid != 0) SetAimVisible(surfaceGrid, ref surfaceGridVisible, false);
            if (surfaceGridBack != 0) SetAimVisible(surfaceGridBack, ref surfaceGridBackVisible, false);
            return;
        }
        if (surfaceGrid == 0)
        {
            (surfaceGrid, surfaceGridBack) = CreateGridPair(".surface", "Gimmick surface", ".surface-back", "Gimmick surface reverse", CeilingGridColor, FlatGridPixels.Value);
            surfaceGridHeight = float.NaN;
        }
        if (!surfaceGridVisible || level != surfaceGridHeight)
        {
            var (head, _) = Poses(0);
            Vector3 center = head.Tracked ? head.Matrix.Position : Vector3.Zero;
            SetAimPose(surfaceGrid, new Matrix34(1, 0, 0, center.X, 0, 0, -1, level, 0, 1, 0, center.Z));
            SetAimPose(surfaceGridBack, new Matrix34(1, 0, 0, center.X, 0, 0, 1, level, 0, -1, 0, center.Z));
            surfaceGridHeight = level;
        }
        SetAimVisible(surfaceGrid, ref surfaceGridVisible, true);
        SetAimVisible(surfaceGridBack, ref surfaceGridBackVisible, true);
    }
}
