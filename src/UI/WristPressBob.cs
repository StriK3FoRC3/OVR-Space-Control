// Wrist menu press bob: a damped spring that dips only the clicked button back and pops it forward.
/// <summary>
/// A click kicks a damped spring. Position 1 = fully pressed in, 0 = at rest, below 0 = the pop forward.
/// Only the clicked button moves (as its own overlay); the rest of the menu stays still.
/// </summary>
internal sealed class WristPressBob
{
    public const float Frequency = 4.5f, Damping = .38f;
    public const float DipPerWidth = .03f, MinDip = .0015f, MaxDip = .009f;
    public const float ButtonSqueeze = .10f, RestAmplitude = .004f;
    private static readonly float Omega = 2 * MathF.PI * Frequency;
    private static readonly float Sigma = Damping * Omega;
    private static readonly float OmegaD = Omega * MathF.Sqrt(1 - Damping * Damping);
    /// <summary>The start speed that makes a press from rest peak at exactly Position 1.</summary>
    internal static readonly float Kick = Omega * MathF.Exp(Damping * MathF.Acos(Damping) / MathF.Sqrt(1 - Damping * Damping));

    public float Position { get; private set; }
    public float Velocity { get; private set; }
    public int Slot { get; private set; } = -1;
    public bool Active => Position != 0 || Velocity != 0;

    /// <summary>A click on this slot. Fast repeated clicks never push the menu much further than one click does.</summary>
    public void Press(int slot)
    {
        if (slot != Slot) (Position, Velocity) = (0, 0); // another button: the old one snaps back, the new one starts clean
        Slot = slot;
        Velocity = Math.Max(Velocity, Kick * (1 - Math.Clamp(Position, 0, 1)));
    }

    /// <summary>Moves the spring on by this many seconds (exact step, so the frame rate does not matter).</summary>
    public void Step(float seconds)
    {
        if (!Active || !(seconds > 0)) return;
        float x0 = Position, v0 = Velocity;
        float e = MathF.Exp(-Sigma * seconds), c = MathF.Cos(OmegaD * seconds), s = MathF.Sin(OmegaD * seconds);
        float x1 = e * (x0 * c + (v0 + Sigma * x0) / OmegaD * s);
        float v1 = e * (v0 * c - (Sigma * v0 + Omega * Omega * x0) / OmegaD * s);
        // Snap to rest so the overlays return to exactly their base pose and the cached Show* calls go quiet.
        if (!float.IsFinite(x1) || !float.IsFinite(v1) || x1 * x1 + v1 / Omega * (v1 / Omega) < RestAmplitude * RestAmplitude) Reset();
        else (Position, Velocity) = (x1, v1);
    }

    public void Reset() => (Position, Velocity, Slot) = (0, 0, -1);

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
