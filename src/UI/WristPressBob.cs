// Wrist menu press bob: a damped spring that dips only the clicked button back and pops it forward.
/// <summary>
/// A click kicks a damped spring. Position 1 = fully pressed in, 0 = at rest, below 0 = the pop forward.
/// Only the clicked button moves (as its own overlay); the rest of the menu stays still.
/// </summary>
internal sealed class WristPressBob
{
    public const float DipPerWidth = .03f, MinDip = .0015f, MaxDip = .009f;
    public const float ButtonSqueeze = .10f;
    /// <summary>The start speed that makes a press from rest peak at exactly Position 1.</summary>
    internal static readonly float Kick = PressSpring.Kick;

    private readonly PressSpring spring = new();
    public float Position => spring.Position;
    public float Velocity => spring.Velocity;
    public int Slot { get; private set; } = -1;
    public bool Active => spring.Active;

    /// <summary>A click on this slot. Fast repeated clicks never push the menu much further than one click does.</summary>
    public void Press(int slot)
    {
        if (slot != Slot) spring.Reset(); // another button: the old one snaps back, the new one starts clean
        Slot = slot;
        spring.Press();
    }

    /// <summary>Moves the spring on by this many seconds (exact step, so the frame rate does not matter).</summary>
    public void Step(float seconds)
    {
        spring.Step(seconds);
        if (!spring.Active) Slot = -1; // at rest: same as the old snap (Reset)
    }

    public void Reset()
    {
        spring.Reset();
        Slot = -1;
    }

    /// <summary>How far (metres) the pressed button dips back at Position 1.</summary>
    public static float DipFor(float baseWidth) => Math.Clamp(baseWidth * DipPerWidth, MinDip, MaxDip);

    /// <summary>The pressed button's current move (<see cref="WristButtonBob.None"/> at rest).</summary>
    public WristButtonBob Button(float baseWidth) => Active && Slot >= 0
        ? new(Slot, DipFor(baseWidth) * Position, ButtonSqueeze * Position) : WristButtonBob.None;
}

/// <summary>
/// The move of the one pressed wrist button: how far it is pushed back (metres, negative = popped forward)
/// and how much it is squeezed (fraction of its width, negative = wider).
/// </summary>
internal readonly record struct WristButtonBob(int Slot, float Depth, float Squeeze)
{
    public static readonly WristButtonBob None = new(-1, 0, 0);

    public bool Moves(int slot) => slot >= 0 && slot == Slot;

    /// <summary>The pose with the dip applied for the pressed slot (the input itself otherwise). The panel's front is local +Z, so back is negative.</summary>
    public Matrix34 Pose(int slot, Matrix34 pose) => Moves(slot) ? WristMenu.InFront(pose, -Depth) : pose;

    public float Width(int slot, float width) => Moves(slot) ? width * (1 - Squeeze) : width;
}
