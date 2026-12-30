// Main window: Direct Walk (a gimmick: the left stick walks and the right stick turns the play space on the normal floor; the Action button does nothing).
using System.Numerics;

internal sealed partial class MainWindow
{
    internal bool DirectWalkSwitchedOn => directWalkMode;

    internal void StartDirectWalk() => directWalkMode = true;

    internal void StopDirectWalk() => directWalkMode = false;

    /// <summary>Direct Walk or Freeze is on: the Action button does nothing (no Space Drag, teleport or flight). Reset still resets.</summary>
    internal bool ActionIgnoredNow => directWalkMode || freezeMode;

    /// <summary>
    /// Direct Walk acts (the sticks are read as the turn set, and with "Lock sticks" on taken from the game). Not while another gimmick is still turning or falling
    /// back to the real floor after it was switched off: the play space is tilted then and that gimmick's own code is moving it.
    /// </summary>
    private bool DirectWalkNow => directWalkMode && !AustralianOn && !australianReturning && !SpidermanSettling;

    /// <summary>The head's walk on the normal floor for a left stick deflection (Spiderman's wall walk with the floor as the surface: up is +Y).</summary>
    internal static Vector3 DirectWalkStep(Vector2 stick, Vector3 headForward, Vector3 headUp, float seconds, float speed) =>
        SpidermanFlipper.Walk(stick, headForward, headUp, Vector3.UnitY, seconds, speed);

    /// <summary>The left stick walks (forward follows where the head looks, along the floor), the right stick turns about the vertical through the head.</summary>
    private void UpdateDirectWalk(float turnStick, Vector2 walkStick, float seconds)
    {
        if (SpidermanViewNow() is not { } view) return;
        Vector3 step = DirectWalkStep(walkStick, view.Forward, view.Up, seconds, directWalkSpeed);
        if (step != Vector3.Zero) space!.Drag(space.CurrentCalibration(), step);
        float yaw = new TurnControls(true, directWalkTurnMultiplier).Angle(turnStick, seconds);
        if (yaw != 0) space!.Turn(view.SeenHead, yaw);
    }
}
