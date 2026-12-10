// OpenVR overlays: custom pattern guide, aim preview, direction lines, aim overlay helpers.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed unsafe partial class OpenVr
{
    private readonly List<ulong> customDots = [];
    private byte[]? customDotTexture;
    private int visibleCustomDots;
    private bool customGuideAimed;
    private readonly List<ulong> customLines = [];
    private readonly List<bool> customLineVisible = [];
    private Vector3[] shownCustomPoints = [];
    private Vector3 shownCustomHead = new(float.NaN);
    // Head movement below this distance does not re-orient the guide overlays.
    private const float CustomGuideHeadTolerance = .01f;

    public void ShowCustomGuide(IReadOnlyList<Vector3>? points, Vector3? start, bool clearAimOnly = false)
    {
        if (clearAimOnly && points is null && customGuideAimed) return;
        customGuideAimed = start.HasValue;
        Vector3 offset = start.HasValue && points is { Count: > 0 } ? start.Value - points[0] : default;
        offset.Y = 0;
        ShowCustomDots(points, offset);
    }

    /// <summary>
    /// The guide never creates more than 2 * MaxCustomGuidePoints - 1 overlays (a dot per shown point and a line between neighbours), so with the app's other
    /// overlays (65 at most, 20 of them wrist menu hover rows) it stays under SteamVR's limit of 128. Longer patterns show an evenly spaced subset of their points.
    /// </summary>
    internal const int MaxCustomGuidePoints = 24;

    // Set when CreateOverlay failed for this guide: nothing more is created (and nothing retried every tick) until the guide is cleared; customGuidePointCap is what exists.
    private bool customGuideCreateFailed;
    private int customGuidePointCap = MaxCustomGuidePoints;

    /// <summary>Which of <paramref name="count"/> points the guide shows when it may show <paramref name="max"/>: all of them, or evenly spaced ones that always include the first and the last.</summary>
    internal static int[] CustomGuideIndices(int count, int max)
    {
        if (count <= 0 || max <= 0) return [];
        if (count <= max) return [.. Enumerable.Range(0, count)];
        if (max == 1) return [0];
        var indices = new int[max];
        for (int i = 0; i < max; i++) indices[i] = (int)((long)i * (count - 1) / (max - 1));
        return indices;
    }

    private void ShowCustomDots(IReadOnlyList<Vector3>? points, Vector3 offset)
    {
        int count = points?.Count ?? 0;
        if (count == 0)
        {
            DestroyCustomGuide();
            shownCustomPoints = [];
            shownCustomHead = new Vector3(float.NaN);
            return;
        }

        var (head, _) = Poses(0);
        Vector3 headPosition = head.Matrix.Position;
        bool pointsChanged = shownCustomPoints.Length != count;
        for (int i = 0; !pointsChanged && i < count; i++)
            pointsChanged = shownCustomPoints[i] != points![i] + offset;
        bool headMoved = !(Vector3.DistanceSquared(headPosition, shownCustomHead) <= CustomGuideHeadTolerance * CustomGuideHeadTolerance);
        if (!pointsChanged && !headMoved) return;

        const int size = 32;
        if (customDotTexture is null)
        {
            customDotTexture = new byte[size * size * 4];
            var color = PatternGuideStyle.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int pixel = 4 * (y * size + x);
                float radius = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f));
                customDotTexture[pixel] = color.R;
                customDotTexture[pixel + 1] = color.G;
                customDotTexture[pixel + 2] = color.B;
                customDotTexture[pixel + 3] = (byte)(255 * Math.Clamp(14.5f - radius, 0, 1));
            }
        }
        byte[] dotTexture = customDotTexture;
        int[] shown = CustomGuideIndices(count, customGuidePointCap);
        HideCustomGuideFrom(shown.Length, shown.Length - 1);
        int drawn = 0;
        for (; drawn < shown.Length; drawn++)
        {
            int i = drawn;
            if (i == customDots.Count)
            {
                ulong dot = customGuideCreateFailed ? 0 : TryCreateGuideOverlay($".custom-dot-{i}", $"Custom pattern point {i + 1}", created =>
                {
                    UploadAimTexture(created, dotTexture, size, size);
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(created, .08f), "Size custom point");
                });
                if (dot == 0) break;
                customDots.Add(dot);
            }
            Vector3 point = points![shown[i]] + offset;
            if (i > 0)
            {
                if (customLines.Count < i)
                {
                    ulong line = customGuideCreateFailed ? 0 : TryCreateGuideOverlay($".custom-line-{i}", $"Custom path segment {i}", created =>
                    {
                        UploadAimTexture(created, [255, 255, 255, 255], 1, 1);
                        Tint(created, PatternGuideStyle.Line);
                    });
                    if (line == 0) break;
                    customLines.Add(line);
                    customLineVisible.Add(false);
                }
                ulong handle = customLines[i - 1];
                var delta = points[shown[i]] - points[shown[i - 1]];
                float length = delta.Length();
                bool show = length > .001f;
                if (show)
                {
                    var along = delta / length;
                    var center = point - delta * .5f;
                    var side = Vector3.Cross(head.Matrix.Position - center, along);
                    if (side.LengthSquared() < 1e-8f)
                        side = Vector3.Cross(MathF.Abs(along.Y) < .9f ? Vector3.UnitY : Vector3.UnitZ, along);
                    side = Vector3.Normalize(side);
                    SetAimPose(handle, Matrix34.FromBasis(along, side, Vector3.Cross(along, side), center));
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(handle, length / .005f), "Set route line aspect");
                    Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(handle, length), "Size route line");
                }
                bool lineVisible = customLineVisible[i - 1];
                SetAimVisible(handle, ref lineVisible, show);
                customLineVisible[i - 1] = lineVisible;
            }
            Vector3 normal = head.Matrix.Position - point;
            normal = normal.LengthSquared() > 1e-6f ? Vector3.Normalize(normal) : Vector3.UnitZ;
            var up = MathF.Abs(normal.Y) > .99f ? Vector3.UnitZ : Vector3.UnitY;
            var right = Vector3.Normalize(Vector3.Cross(up, normal));
            SetAimPose(customDots[i], Matrix34.FromBasis(right, Vector3.Cross(normal, right), normal, point));
            if (i >= visibleCustomDots)
            {
                bool visible = false;
                SetAimVisible(customDots[i], ref visible, true);
                visibleCustomDots = i + 1;
            }
        }
        if (drawn < shown.Length)
        {
            // CreateOverlay failed: the overlays that exist are all this guide can use. Draw it again as an evenly spaced subset of that size (this creates nothing).
            customGuidePointCap = drawn;
            ShowCustomDots(points, offset);
            return;
        }
        shownCustomPoints = new Vector3[count];
        for (int i = 0; i < count; i++) shownCustomPoints[i] = points![i] + offset;
        shownCustomHead = headPosition;
    }

    /// <summary>Creates one guide overlay and sets it up. If SteamVR refuses, it logs, stops all further creating for this guide and returns 0.</summary>
    private ulong TryCreateGuideOverlay(string suffix, string label, Action<ulong> setup)
    {
        ulong handle = 0;
        try
        {
            handle = CreateAimOverlay(suffix, label);
            setup(handle);
            return handle;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (handle != 0) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(handle);
            customGuideCreateFailed = true;
            DebugLog.ErrorLimited($"Custom pattern guide: overlay {customDots.Count + customLines.Count + 1} could not be created, the guide shows fewer points", exception);
            return 0;
        }
    }

    /// <summary>The guide is cleared: every overlay it made is destroyed and a failed create is forgotten.</summary>
    private void DestroyCustomGuide()
    {
        foreach (ulong line in customLines) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(line);
        foreach (ulong dot in customDots) ((delegate* unmanaged<ulong, int>)Slot(overlay, 3))(dot);
        customLines.Clear();
        customLineVisible.Clear();
        customDots.Clear();
        visibleCustomDots = 0;
        customGuideCreateFailed = false;
        customGuidePointCap = MaxCustomGuidePoints;
    }

    private void HideCustomGuideFrom(int firstDot, int firstLine)
    {
        for (int i = Math.Max(0, firstLine); i < customLines.Count; i++)
        {
            bool visible = customLineVisible[i];
            SetAimVisible(customLines[i], ref visible, false);
            customLineVisible[i] = visible;
        }
        for (int i = firstDot; i < visibleCustomDots; i++)
        {
            bool visible = true;
            SetAimVisible(customDots[i], ref visible, false);
        }
        visibleCustomDots = Math.Min(visibleCustomDots, firstDot);
    }

    public void Preview(AimPreview? aim, Vector3 eye = default, CircleControls? circle = null, SweepControls? sweep = null)
    {
        if (aim is AimPreview current && previewValid != current.CanTeleport)
        {
            Tint(marker, current.CanTeleport ? PatternGuideStyle.Point : InterfaceStyle.PointerRed);
            Tint(laser, current.CanTeleport ? PatternGuideStyle.Line : InterfaceStyle.PointerRed);
            previewValid = current.CanTeleport;
            flightLineColor = null;
        }

        if (aim?.FloorPoint is Vector3 target)
        {
            // The overlay faces upward, with its center just above the tracking floor.
            var pose = new Matrix34(1, 0, 0, target.X, 0, 0, 1, .015f, 0, -1, 0, target.Z);
            SetAimPose(marker, pose);
        }
        SetAimVisible(marker, ref markerVisible, aim?.FloorPoint is not null);

        ShowDirectionLine(aim, eye);
        if (aim is { CanTeleport: true, FloorPoint: Vector3 center } && (circle.HasValue || sweep.HasValue))
        {
            var layout = (CirclePoints: circle?.Points ?? 0, Rows: sweep?.Rows ?? 0,
                PointsPerRow: sweep?.PointsPerRow ?? 0, Random: sweep?.Random ?? circle?.Random ?? false, GapRatio: sweep is { } spacing ? spacing.EffectiveRowDistance / spacing.Width : 0, Stacked: sweep?.Stacked ?? false);
            if (guideLayout != layout)
            {
                byte[] texture = sweep is { } sweepStyle ? SweepGuide.MakeTexture(sweepStyle) : CircleGuide.MakeTexture(layout.CirclePoints, layout.Random);
                UploadAimTexture(circleGuide, texture, CircleGuide.Size, CircleGuide.Size);
                guideLayout = layout;
                guideRevision++;
                upperGuideTexture = reversedGuideTexture = null;
            }
            float width = sweep is { } rows
                ? SweepGuide.OverlayWidth(rows)
                : (float)circle!.Value.Radius / CircleGuide.RadiusFraction;
            if (guideWidth != width)
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))
                    (circleGuide, width), "Size pattern guide");
                guideWidth = width;
            }
            var pose = sweep is { } sweepPose ? SweepGuide.Pose(center, eye, sweepPose)
                : CircleGuide.Pose(center, FloorPattern.StartAngle(center, eye));
            SetAimPose(circleGuide, pose);
            SetAimVisible(circleGuide, ref circleGuideVisible, true);
            PreviewUpperLayers(sweep, pose, width);
        }
        else
        {
            SetAimVisible(circleGuide, ref circleGuideVisible, false);
            PreviewUpperLayers(null, default, 0);
        }
    }

    private void PreviewUpperLayers(SweepControls? sweep, Matrix34 pose, float width)
    {
        int upperCount = (sweep?.Layers ?? 1) - 1;
        for (int i = 0; i < upperGuides.Length; i++)
        {
            ref var layer = ref upperGuides[i];
            if (i >= upperCount)
            {
                if (layer.Handle != 0) SetAimVisible(layer.Handle, ref layer.Visible, false);
                continue;
            }
            var settings = sweep!.Value;
            if (layer.Handle == 0)
                layer.Handle = CreateAimOverlay($".pattern-layer-{i + 1}", $"Sweep layer {i + 2}");
            if (layer.Revision != guideRevision)
            {
                byte[] texture = i % 2 == 0
                    ? (reversedGuideTexture ??= SweepGuide.MakeTexture(settings, markStart: false, reverse: true))
                    : (upperGuideTexture ??= SweepGuide.MakeTexture(settings, markStart: false));
                UploadAimTexture(layer.Handle, texture, CircleGuide.Size, CircleGuide.Size);
                layer.Revision = guideRevision;
            }
            if (layer.Width != width)
            {
                Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(layer.Handle, width), "Size sweep layer");
                layer.Width = width;
            }
            SetAimPose(layer.Handle, pose.Translate(SweepGuide.LayerOffset(settings, i + 1)));
            SetAimVisible(layer.Handle, ref layer.Visible, true);
        }
    }

    public void ShowDirectionLine(AimPreview? aim, Vector3 eye = default, Color? flightColor = null, float flightOpacity = 1f)
    {
        var beam = aim?.Laser(eye);
        if (beam is { } line)
        {
            if (flightColor is Color color && flightLineColor != color)
            {
                Tint(laser, color);
                flightLineColor = color;
                previewValid = null;
            }
            SetLaserOpacity(flightColor.HasValue ? flightOpacity : 1f);
            SetLaserSize(line.Length, flightColor.HasValue ? .006f : .009f);
            SetAimPose(laser, line.Pose);
        }
        SetAimVisible(laser, ref laserVisible, beam.HasValue);
    }

    /// <summary>
    /// The flight direction line, rigidly attached to a controller: aim and eye are in that controller's local frame, so the
    /// play space moving or the driver rotating cannot make it lag. Any later <see cref="ShowDirectionLine"/> places it absolutely again.
    /// </summary>
    public void ShowControllerDirectionLine(uint device, AimPreview localAim, Vector3 localEye, Color color, float opacity = 1f)
    {
        if (localAim.Laser(localEye) is not { } line) { ShowDirectionLine(null); return; }
        if (flightLineColor != color)
        {
            Tint(laser, color);
            flightLineColor = color;
            previewValid = null;
        }
        SetLaserOpacity(opacity);
        SetLaserSize(line.Length, .006f);
        var relative = line.Pose;
        // SetOverlayTransformTrackedDeviceRelative (IVROverlay_028 slot 35).
        Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, 35))(laser, device, &relative), "Attach flight direction line");
        SetAimVisible(laser, ref laserVisible, true);
    }

    private float laserOpacity = 1f;
    // The size last sent to the laser overlay (NaN = unknown, set again by the next call; CreateLaser resets it): the length is constant while flying.
    private float laserSentLength = float.NaN, laserSentThickness = float.NaN;

    private void SetLaserSize(float length, float thickness)
    {
        if (MathF.Abs(length - laserSentLength) < 1e-4f && thickness == laserSentThickness) return;
        float texelAspect = length / (thickness * LaserWidth / LaserHeight);
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 18))(laser, texelAspect), "Set laser aspect ratio");
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 22))(laser, length), "Size laser");
        laserSentLength = length;
        laserSentThickness = thickness;
    }

    /// <summary>The laser doubles as the flight direction line, which honors the play space center transparency.</summary>
    private void SetLaserOpacity(float opacity)
    {
        opacity = Math.Clamp(opacity, 0f, 1f);
        if (opacity == laserOpacity) return;
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, 16))(laser, opacity), "Set flight direction line opacity");
        laserOpacity = opacity;
    }

    private void SetAimPose(ulong handle, Matrix34 pose) =>
        Check(((delegate* unmanaged<ulong, int, Matrix34*, int>)Slot(overlay, 33))(handle, Standing, &pose), "Position aim overlay");

    private void Tint(ulong handle, Color color) =>
        Check(((delegate* unmanaged<ulong, float, float, float, int>)Slot(overlay, 14))
            (handle, color.R / 255f, color.G / 255f, color.B / 255f), "Color aim overlay");

    private void SetAimVisible(ulong handle, ref bool visible, bool show)
    {
        if (show == visible) return;
        Check(((delegate* unmanaged<ulong, int>)Slot(overlay, show ? 43 : 44))(handle), "Set aim overlay visibility");
        visible = show;
    }
}
