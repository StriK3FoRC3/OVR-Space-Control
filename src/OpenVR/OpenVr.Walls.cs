// OpenVR overlays: walls, play-space center marker, floor, ceiling and gimmick surface grids, and the edge-faded grid images (one for walls, one for the flat grids: floor, ceiling, gimmick surface).
using System.Numerics;

internal sealed unsafe partial class OpenVr
{
    private const float BoundaryGridWidth = 16f;
    private ulong ceilingGrid, ceilingGridBack;
    private bool ceilingGridVisible, ceilingGridBackVisible;
    private float ceilingGridHeight = float.NaN, ceilingGridOpacity = float.NaN; // opacity last sent (NaN = unknown)
    private Vector2 ceilingGridCenter;
    private bool ceilingGridPosed;

    private readonly ulong[] wallGrids = new ulong[10];
    private readonly bool[] wallGridVisible = new bool[10];
    private readonly ulong[] wallGridBack = new ulong[10];
    private readonly bool[] wallGridBackVisible = new bool[10];

    private readonly Vector2[] wallGridCenter = new Vector2[10];
    private readonly DragWall?[] wallGridShown = new DragWall?[10];

    /// <summary>The height of a wall grid's centre when the head is at or below it: the grid stands on the floor (half its 16 m).</summary>
    internal const float WallGridBaseHeight = BoundaryGridWidth / 2;

    /// <summary>
    /// A wall grid's centre for a head position: (offset along the wall's right axis from <c>wall.Center</c>, centre height), both whole cells (<see cref="FlatGridCell"/>),
    /// so the lines stay where they are in the world. The offset follows the head along the wall, the head's distance from the wall does not matter. The height is the
    /// floor-standing 8 m while the head is at or below it, above that it follows the head in whole cells. Same sticky rule as <see cref="FlatGridCenterFor"/>:
    /// <paramref name="current"/> stays while the head is within one cell on both axes. Head not tracked (null): the current centre stays ((0, 8) the first time).
    /// </summary>
    internal static Vector2 WallGridCenterFor(Vector2? current, DragWall wall, Vector3? head)
    {
        if (head is not Vector3 h) return current ?? new Vector2(0, WallGridBaseHeight);
        Vector3 right = Vector3.Cross(Vector3.UnitY, wall.Normal);
        // The flat rule works on (X, Z): here the offset along the wall and the height above the base height (never below it).
        var along = new Vector3(Vector3.Dot(h - wall.Center, right), 0, MathF.Max(0, h.Y - WallGridBaseHeight));
        Vector2? shifted = current is Vector2 c ? new Vector2(c.X, c.Y - WallGridBaseHeight) : null;
        Vector2 center = FlatGridCenterFor(shifted, along);
        return new Vector2(center.X, center.Y + WallGridBaseHeight);
    }

    /// <summary>The point a wall grid is drawn around for a centre from <see cref="WallGridCenterFor"/>: on the wall's plane, moved along its right axis, at the centre height.</summary>
    internal static Vector3 WallGridPoint(DragWall wall, Vector2 center) =>
        (wall.Center + Vector3.Cross(Vector3.UnitY, wall.Normal) * center.X) with { Y = center.Y };

    /// <summary>The centre a shown wall grid takes this tick: followed from its last centre while the same wall stays showing, else fresh (the cell nearest the head). Head not tracked: a posed grid keeps its place.</summary>
    private Vector2 WallGridCenterNow(int slot, DragWall wall, Vector3? head)
    {
        bool same = wallGridShown[slot] is DragWall last && last == wall && (wallGridVisible[slot] || head is null);
        return WallGridCenterFor(same ? wallGridCenter[slot] : null, wall, head);
    }

    private void PoseWallGrid(int i, DragWall wall, Vector2 center)
    {
        Vector3 right = Vector3.Cross(Vector3.UnitY, wall.Normal);
        Vector3 point = WallGridPoint(wall, center);
        SetAimPose(wallGrids[i], Matrix34.FromBasis(right, Vector3.UnitY, wall.Normal, point));
        SetAimPose(wallGridBack[i], Matrix34.FromBasis(-right, Vector3.UnitY, -wall.Normal, point));
    }

    /// <summary>
    /// A steady wall set that is showing: the grids follow the head along the wall (and up it). One head read; poses are sent only for the grids whose centre changed.
    /// Walls that are not showing as they are now are left to <see cref="ShowWalls"/>.
    /// </summary>
    public void FollowWalls(IReadOnlyList<DragWall> walls, bool second = false)
    {
        bool read = false;
        Vector3? head = null;
        for (int slot = 0; slot < Math.Min(4, walls.Count); slot++)
        {
            int i = slot + (second ? 5 : 0);
            if (wallGrids[i] == 0 || !wallGridVisible[i] || wallGridShown[i] is not DragWall shown || shown != walls[slot]) continue;
            if (!read) (head, read) = (FlatGridHead(), true);
            if (head is null) return;
            Vector2 center = WallGridCenterFor(wallGridCenter[i], walls[slot], head);
            if (center == wallGridCenter[i]) continue;
            PoseWallGrid(i, walls[slot], center);
            wallGridCenter[i] = center;
        }
    }

    /// <summary>
    /// Draws up to four wall grids (and the preview of the one being placed). <paramref name="second"/> picks Spiderman mode's own set of overlays, so both lists can show together.
    /// Each wall's grid follows the head along the wall (<see cref="WallGridCenterFor"/>); the preview stays at the aim point.
    /// </summary>
    public void ShowWalls(IReadOnlyList<DragWall> walls, float opacity, DragWall? preview = null, bool second = false)
    {
        Vector3? head = opacity > 0 && walls.Count > 0 ? FlatGridHead() : null;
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
                if (i % 5 == highlightedWall) { Tint(wallGrids[i], WallRemoveColor); Tint(wallGridBack[i], WallRemoveColor); }
            }
            Vector2 center = previewSlot ? new Vector2(0, WallGridBaseHeight) : WallGridCenterNow(i, wall, head);
            PoseWallGrid(i, wall, center);
            wallGridCenter[i] = center;
            wallGridShown[i] = previewSlot ? null : wall;
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(wallGrids[i], previewSlot ? opacity * .55f : opacity), "Fade wall grid");
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(wallGridBack[i], previewSlot ? opacity * .55f : opacity), "Fade reverse wall grid");
            SetAimVisible(wallGrids[i], ref wallGridVisible[i], true);
            SetAimVisible(wallGridBack[i], ref wallGridBackVisible[i], true);
        }
    }

    private int highlightedWall = -1;

    /// <summary>The overlay slots of a wall's grid pair in both sets (Space Drag's and Spiderman's can both draw the same walls on top of each other); none for -1.</summary>
    internal static int[] WallGridSlots(int wall) => wall < 0 ? [] : [wall, wall + 5];

    /// <summary>
    /// Edit walls mode: tints the wall (and its reverse side) pointed at red, every other wall the normal colour; -1 = none. Both overlay sets get the tint, so a second
    /// set drawn on top (Show boundaries with Spiderman's button) cannot cover it. Overlay calls are made only when the wall changes.
    /// </summary>
    public void HighlightWall(int wall)
    {
        if (wall == highlightedWall) return;
        TintWallGrids(highlightedWall, WallGridColor);
        TintWallGrids(wall, WallRemoveColor);
        highlightedWall = wall;
    }

    private void TintWallGrids(int wall, Color color)
    {
        foreach (int grid in WallGridSlots(wall))
        {
            if (wallGrids[grid] == 0) continue;
            Tint(wallGrids[grid], color);
            Tint(wallGridBack[grid], color);
        }
    }

    internal const int GridSize = 1024;

    internal static readonly Color WallGridColor = Color.FromArgb(130, 210, 255);
    /// <summary>The tint of the wall pointed at in Edit walls mode (Boost removes it).</summary>
    internal static readonly Color WallRemoveColor = Color.FromArgb(255, 80, 80);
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
            // The size slider sets the width up to two meters away; farther away the marker grows with the distance, so it looks the same size. An untracked head keeps the last scale.
            if (head.Tracked && float.IsFinite(distance))
                centerMarkerDistanceScale = CenterMarkerScale.For(distance);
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
    private Vector2 floorGridCenter;
    private bool floorGridPosed;

    /// <summary>
    /// One cell of the flat grid image (a line every 32 px) in meters: the flat grids (floor, ceiling, gimmick surface) move their centre in whole cells,
    /// so their lines stay where they are in the world.
    /// </summary>
    internal const float FlatGridCell = BoundaryGridWidth * 32f / GridSize;

    /// <summary>
    /// A flat grid's centre (X, Z) for a head position: a whole number of cells. No centre yet: the cell nearest the head. Otherwise the current centre stays
    /// while the head is within one cell of it on both axes (no flicker at a cell border), beyond that the cell nearest the head. Y of the head does not matter.
    /// Head not tracked (null): the current centre stays (the world origin the first time).
    /// </summary>
    internal static Vector2 FlatGridCenterFor(Vector2? current, Vector3? headPosition)
    {
        if (headPosition is not Vector3 head) return current ?? Vector2.Zero;
        if (current is Vector2 c && MathF.Abs(head.X - c.X) <= FlatGridCell && MathF.Abs(head.Z - c.Y) <= FlatGridCell) return c;
        return new Vector2(
            MathF.Round(head.X / FlatGridCell, MidpointRounding.AwayFromZero) * FlatGridCell,
            MathF.Round(head.Z / FlatGridCell, MidpointRounding.AwayFromZero) * FlatGridCell);
    }

    /// <summary>
    /// The centre a flat grid (floor, ceiling, gimmick surface) takes this tick so it stays under the head: <see cref="FlatGridCenterFor"/> from its last centre while it
    /// is showing. Not posed yet, or hidden since: it starts again at the cell nearest the head. Head not tracked (null): a posed grid keeps its centre.
    /// </summary>
    internal static Vector2 FlatGridCenterNow(Vector2 center, bool posed, bool visible, Vector3? headPosition) =>
        FlatGridCenterFor(posed && (visible || headPosition is null) ? center : null, headPosition);

    /// <summary>The head's standing position for centring a flat grid (one device read); null while it is not tracked.</summary>
    private Vector3? FlatGridHead()
    {
        var head = HeadPose(Standing);
        return head.Tracked ? head.Matrix.Position : null;
    }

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
            floorGridPosed = false;
        }
        // The grid stays under the head: the centre moves in whole cells. After being hidden it starts again at the cell nearest the head.
        Vector2 center = FlatGridCenterNow(floorGridCenter, floorGridPosed, floorGridVisible, FlatGridHead());
        if (!floorGridPosed || center != floorGridCenter || floor != floorGridHeight)
        {
            SetAimPose(floorGrid, new Matrix34(1, 0, 0, center.X, 0, 0, 1, floor + .015f, 0, -1, 0, center.Y));
            floorGridCenter = center;
            floorGridHeight = floor;
            floorGridPosed = true;
        }
        SetAimVisible(floorGrid, ref floorGridVisible, true);
    }
    public void ShowCeiling(float height, float opacity)
    {
        if (opacity <= 0)
        {
            if (ceilingGrid != 0) SetAimVisible(ceilingGrid, ref ceilingGridVisible, false);
            if (ceilingGridBack != 0) SetAimVisible(ceilingGridBack, ref ceilingGridBackVisible, false);
            ceilingGridOpacity = float.NaN;
            return;
        }

        if (ceilingGrid == 0)
        {
            (ceilingGrid, ceilingGridBack) = CreateGridPair(".ceiling", "Ceiling height preview", ".ceiling-back", "Ceiling reverse", CeilingGridColor, FlatGridPixels.Value);
            ceilingGridHeight = float.NaN;
            ceilingGridOpacity = float.NaN;
            ceilingGridPosed = false;
        }

        // The grid stays above the head like the floor grid stays under it: the centre moves in whole cells, the pose is sent only on a change.
        Vector2 center = FlatGridCenterNow(ceilingGridCenter, ceilingGridPosed, ceilingGridVisible, FlatGridHead());
        if (!ceilingGridPosed || center != ceilingGridCenter || height != ceilingGridHeight)
        {
            SetAimPose(ceilingGrid, new Matrix34(1, 0, 0, center.X, 0, 0, -1, height, 0, 1, 0, center.Y));
            SetAimPose(ceilingGridBack, new Matrix34(1, 0, 0, center.X, 0, 0, 1, height, 0, -1, 0, center.Y));
            ceilingGridCenter = center;
            ceilingGridHeight = height;
            ceilingGridPosed = true;
        }
        if (opacity != ceilingGridOpacity)
        {
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(ceilingGrid, opacity), "Fade ceiling grid");
            Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(ceilingGridBack, opacity), "Fade reverse ceiling grid");
            ceilingGridOpacity = opacity;
        }
        SetAimVisible(ceilingGrid, ref ceilingGridVisible, true);
        SetAimVisible(ceilingGridBack, ref ceilingGridBackVisible, true);
    }
    private ulong surfaceGrid, surfaceGridBack;
    private bool surfaceGridVisible, surfaceGridBackVisible;
    private float surfaceGridHeight = float.NaN;
    private Vector2 surfaceGridCenter;
    private bool surfaceGridPosed;

    /// <summary>Australian mode's surface (the ceiling plane the user stands on): a horizontal grid of its own, so Space Drag's ceiling can show beside it. Null hides it. It follows the head like the floor and ceiling grids.</summary>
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
            surfaceGridPosed = false;
        }
        Vector2 center = FlatGridCenterNow(surfaceGridCenter, surfaceGridPosed, surfaceGridVisible, FlatGridHead());
        if (!surfaceGridPosed || center != surfaceGridCenter || level != surfaceGridHeight)
        {
            SetAimPose(surfaceGrid, new Matrix34(1, 0, 0, center.X, 0, 0, -1, level, 0, 1, 0, center.Y));
            SetAimPose(surfaceGridBack, new Matrix34(1, 0, 0, center.X, 0, 0, 1, level, 0, -1, 0, center.Y));
            surfaceGridCenter = center;
            surfaceGridHeight = level;
            surfaceGridPosed = true;
        }
        SetAimVisible(surfaceGrid, ref surfaceGridVisible, true);
        SetAimVisible(surfaceGridBack, ref surfaceGridBackVisible, true);
    }
}
