// Main window: editing walls while placing them: Boost undo, Edit walls mode (point at a wall, Boost removes it), the pointing maths, the red wall highlight and the Boost press edge.
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Edit walls mode is placing plus this flag; it is read through <see cref="EditingWalls"/>, so it can never outlive the placing flags.</summary>
    private bool wallEditFlag;
    private bool wallBoostWasHeld, wallBoostPrimed;
    private int wallHighlight = -1, wallHighlightSends;

    /// <summary>Edit walls mode is on: either walls button started placing and the edit flag is set. Everything that pauses, shows, ends or cancels placing does the same for it.</summary>
    internal bool EditingWalls => wallEditFlag && PlacingAnyWalls;

    /// <summary>Half the width of a wall's drawn grid in metres.</summary>
    internal const float WallGridHalfWidth = 8f;

    /// <summary>
    /// The wall a ray points at: the nearest along the ray whose plane it meets in front of <paramref name="start"/>, inside the drawn grid (at most 8 m to either side of the
    /// centre, at most 8 m above or below its height). The grids follow the head, so with <paramref name="head"/> the centre is the one drawn now (nearest cell, see
    /// <see cref="OpenVr.WallGridCenterFor"/>); without it the grid around <c>wall.Center</c> standing on the floor (between the floor and 16 m). -1 when none. Pure: no OpenVR, so the self-tests call it directly.
    /// </summary>
    internal static int PointedWall(IReadOnlyList<DragWall> walls, Vector3 start, Vector3 direction, Vector3? head = null)
    {
        int best = -1;
        float bestTime = float.MaxValue;
        for (int i = 0; i < walls.Count; i++)
        {
            var wall = walls[i];
            float slope = Vector3.Dot(direction, wall.Normal);
            if (!(MathF.Abs(slope) > 1e-6f)) continue; // parallel (or not a number): never meets the plane
            float time = Vector3.Dot(wall.Center - start, wall.Normal) / slope;
            if (!(time > 0) || time >= bestTime) continue; // behind the controller
            Vector3 hit = start + direction * time;
            Vector3 right = Vector3.Cross(Vector3.UnitY, wall.Normal);
            Vector2 center = OpenVr.WallGridCenterFor(null, wall, head);
            if (!(MathF.Abs(hit.Y - center.Y) <= WallGridHalfWidth) || !(MathF.Abs(Vector3.Dot(hit - wall.Center, right) - center.X) <= WallGridHalfWidth)) continue;
            (best, bestTime) = (i, time);
        }
        return best;
    }

    /// <summary>
    /// One tick's Boost state while placing: true on the press (the rising edge, from a state remembered here). Ignored while a placing drag is in progress and while Spiderman's
    /// space turns (the same rule an Action press has). The first tick after <see cref="WallBoostIdle"/> only learns the state: a Boost held before placing is no press.
    /// </summary>
    private bool WallBoostPress(bool held, bool dragging)
    {
        bool edge = held && wallBoostPrimed && !wallBoostWasHeld;
        (wallBoostWasHeld, wallBoostPrimed) = (held, true);
        return edge && !dragging && !spiderman.Turning;
    }

    /// <summary>Placing is not running this tick (or the dashboard is open): the next placing tick must learn the Boost state first.</summary>
    private void WallBoostIdle() => wallBoostPrimed = false;

    /// <summary>
    /// Boost pressed while placing. Fresh placing: removes the wall placed last. Edit walls mode: removes the wall the aim points at (the others keep their order); the last
    /// one going turns edit mode into plain placing. The list is saved; the caller shows the grids.
    /// </summary>
    private void ApplyWallBoost(AimPreview? aim, Vector3? head = null)
    {
        if (!EditingWalls)
        {
            if (walls.Count == 0)
            {
                ready = status = "No wall to remove.";
                return;
            }
            int number = walls.Count;
            walls.RemoveAt(number - 1);
            SaveWallsSoon();
            ready = status = $"Wall {number} removed.";
            return;
        }
        int pointed = aim is { } ray ? PointedWall(walls, ray.Start, ray.Direction, head) : -1;
        if (pointed < 0)
        {
            ready = status = "Point at a wall and press Boost to remove it.";
            return;
        }
        walls.RemoveAt(pointed);
        SaveWallsSoon();
        if (walls.Count == 0)
        {
            wallEditFlag = false;
            ready = status = "Last wall removed. Aim the laser at the floor and press Action to place a wall.";
        }
        else ready = status = $"Wall removed. {walls.Count} of 4 placed.";
    }

    /// <summary>
    /// Edit walls mode: the wall pointed at gets the red remove tint, the others the normal one. Overlay calls only when the highlighted wall changes.
    /// </summary>
    private void UpdateWallHighlight(AimPreview? aim, Vector3? head = null) =>
        SetWallHighlight(EditingWalls && aim is { } ray ? PointedWall(walls, ray.Start, ray.Direction, head) : -1);

    private void SetWallHighlight(int wall)
    {
        if (wall == wallHighlight) return;
        vr?.HighlightWall(wall);
        wallHighlight = wall;
        wallHighlightSends++;
    }

    /// <summary>The normal colour comes back as soon as edit mode is not running (however it ended), and while the dashboard is open.</summary>
    private void ReleaseWallHighlight(bool dashboardVisible)
    {
        if (wallHighlight >= 0 && (dashboardVisible || !(EditingWalls && PlacingNow(out _)))) SetWallHighlight(-1);
    }

    /// <summary>
    /// The walls button when walls are placed and no placing runs and editing is possible: starts Edit walls mode (the walls stay). The caller has run the
    /// <see cref="PrepareWallRemoval"/> gate. False when this press is not that one. Space Drag's own placing laser runs only in the Space Drag and 3D Space Drag
    /// modes (Flight's Boost is the flight boost); in any other mode the Space Drag button and the wrist item edit as Spiderman's placing does (its laser runs in any mode).
    /// </summary>
    private bool StartWallEditing(bool forSpiderman)
    {
        if (PlacingAnyWalls || walls.Count == 0 || GimmickSettling) return false;
        forSpiderman |= !(IsDragMode && mode != TeleportMode.Flight);
        CancelAction();
        placeDragging = false;
        placingWalls = !forSpiderman;
        placingSpidermanWalls = forSpiderman;
        wallEditFlag = true;
        if (forSpiderman) spidermanWallFadeUntil = AppClock.Ms; else wallFadeUntil = AppClock.Ms;
        ready = status = "Edit walls: Boost removes the wall you point at. Action on the floor adds one. Reset ends.";
        return true;
    }
}
